using System.Collections.Concurrent;
using System.Data.Common;

using GenHTTP.Api.Content;

using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Compilation;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Problems;
using GenHTTP.Lambda.Services.Storage;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Deployment;

/// <summary>
/// Compiles lambdas with Roslyn and keeps the built handlers around: one for
/// what a lambda has online, and one for the preview of each of its features.
/// </summary>
/// <remarks>
/// Everything runs in this process for now. Once lambdas are moved into their
/// own containers, this is the service that would start and track them.
///
/// A preview is built exactly like the lambda, from the feature's files, into
/// a place of its own: its own resources, and the feature's copies of the
/// workspace, the secrets and the database to read and write - so trying a
/// feature can do anything to the data without the lambda noticing.
/// </remarks>
public sealed class DeploymentService : IDeploymentService, IDisposable
{
    private readonly ConcurrentDictionary<Slot, CompiledLambda> _deployed = [];

    /// <summary>
    /// What is online but would not build, and why - so the requests to it
    /// are told at once instead of each compiling it again.
    /// </summary>
    private readonly ConcurrentDictionary<Slot, Breakage> _broken = [];

    /// <summary>
    /// What the lambdas were handed to reach the platform with, taken back as it goes.
    /// </summary>
    private readonly LambdaConnections _connections = new();

    /// <summary>
    /// Lets each slot (a lambda or one of its feature previews) be built once
    /// at a time, without blocking other lambdas while its startup runs.
    /// What is compiled on the way still takes the turn of the process
    /// (<see cref="CompilationGate"/>).
    /// </summary>
    private readonly Lock _gatesLock = new();

    private readonly Dictionary<Slot, SlotGate> _gates = [];

    /// <summary>
    /// Builds currently in flight per slot, so stopping, blocking or deleting
    /// a lambda cancels a hung startup instead of waiting for its timeout.
    /// </summary>
    private readonly ConcurrentDictionary<Slot, CancellationTokenSource> _active = [];

    #region Get-/Setters

    private IStorageService Storage { get; }

    private CompiledAssemblies Assemblies { get; }

    private CompilationGate Compiling { get; }

    private ServerRegistry Servers { get; }

    private ICapabilityCatalog Capabilities { get; }

    private ICapabilityRules Rules { get; }

    private ILimitsService Limits { get; }

    private IDatabaseProvider Provider { get; }

    private IProblemReporter Problems { get; }

    private LambdaOptions Options { get; }

    private ILogger Logger { get; }

    #endregion

    #region Initialization

    public DeploymentService(IStorageService storage, CompiledAssemblies assemblies, CompilationGate compiling, ServerRegistry servers, ICapabilityCatalog capabilities,
                             ICapabilityRules rules, ILimitsService limits, IDatabaseProvider provider, IProblemReporter problems,
                             LambdaOptions options, ILogger<DeploymentService> logger)
    {
        Storage = storage;
        Assemblies = assemblies;
        Compiling = compiling;
        Servers = servers;
        Capabilities = capabilities;
        Rules = rules;
        Limits = limits;
        Provider = provider;
        Problems = problems;
        Options = options;
        Logger = logger;

        ModuleCatalog.LoadModules();
    }

    #endregion

    #region Functionality

    public async ValueTask<CompilationOutcome> ValidateAsync(IReadOnlyList<VersionFile> files, long? lambdaId = null, BuildSettings? settings = null,
                                                            CancellationToken cancellation = default)
    {
        var id = lambdaId ?? 0;

        // a lambda that does not exist yet would be made in the default tier
        settings ??= Rules.SettingsFor(Limits.Get().DefaultTier);

        using var turn = await Compiling.CompileAsync(cancellation);

        try
        {
            // seconds of work, which a reactor would spend not serving (see
            // Offload) - the C# read for it as well, and nothing else
            var (outcome, _) = await Offload.Run(() => LambdaCompiler.CompileAsync(new CompilationRequest(LambdaSource.Compiled(files), Storage.GetResourceDirectory(id),
                                                                                                          Assemblies.DirectoryOf(id), $"check_{id}", false,
                                                                                                          settings, Provider.Binding,
                                                                                                          CapabilityGate.Of(Capabilities.Installed, settings))),
                                                  cancellation);

            return outcome;
        }
        catch (Exception e)
        {
            Logger.LogWarning(e, "Failed to check code of lambda #{LambdaId}", lambdaId);

            return CompilationOutcome.Failed(e.Message);
        }
    }

    public CodeSurface SurfaceOf(BuildSettings settings) => CodeSurface.Of(CapabilityGate.Of(Capabilities.Installed, settings), Provider.Binding);

    public async ValueTask<CompilationOutcome> ActivateAsync(long lambdaId, int version, BuildSettings settings, CancellationToken cancellation = default)
    {
        var outcome = await ActivateAsync(new Slot(lambdaId, null), version, settings, () => Storage.Read(lambdaId, version), cancellation);

        // the version a problem is about may be put online again, and build now
        if (outcome.Success)
        {
            Problems.Recover(ProblemKind.LambdaBuild, ProblemSubjects.Build(lambdaId, version));
        }

        return outcome;
    }

    public ValueTask<IHandler> ResolveAsync(long lambdaId, int version, BuildSettings settings, CancellationToken cancellation = default)
        => ResolveAsync(new Slot(lambdaId, null), version, settings, cancellation);

    public ValueTask<CompilationOutcome> PreviewAsync(long lambdaId, long featureId, int preview, IReadOnlyList<VersionFile> files, BuildSettings settings,
                                                      CancellationToken cancellation = default)
        => ActivateAsync(new Slot(lambdaId, featureId), preview, settings, () => files, cancellation);

    public ValueTask<IHandler> ResolvePreviewAsync(long lambdaId, long featureId, int preview, BuildSettings settings,
                                                   CancellationToken cancellation = default)
        => ResolveAsync(new Slot(lambdaId, featureId), preview, settings, cancellation);

    /// <summary>
    /// Builds what a slot is to serve and makes it what it serves.
    /// </summary>
    /// <param name="stamp">Which build this is: the version, or the deployment of a preview</param>
    /// <param name="read">Where the files come from</param>
    private async ValueTask<CompilationOutcome> ActivateAsync(Slot slot, int stamp, BuildSettings settings, Func<IReadOnlyList<VersionFile>?> read,
                                                              CancellationToken cancellation)
    {
        if (IsDeployed(slot, stamp, settings))
        {
            return CompilationOutcome.Succeeded();
        }

        /*
         * Everything from reading the version on happens inside the slot's
         * lock, not only the compilation. The requests that reach a lambda
         * nobody has compiled since the server started - or since its
         * connectivity changed - all arrive here together, and each of them
         * would copy out its resources and read its C# before queueing for the
         * compiler. The first one does it and the others find it done, while
         * other lambdas build without waiting for this slot.
         */
        using var turn = await EnterSlotAsync(slot, cancellation);

        if (IsDeployed(slot, stamp, settings))
        {
            return CompilationOutcome.Succeeded();
        }

        /*
         * Copying out the resources of a version and compiling it takes from a
         * moment to seconds. The request that asked for it waits either way;
         * the other connections of its reactor should not have to (see Offload).
         */
        return await Offload.Run(() => BuildAsync(slot, stamp, settings, read, cancellation), cancellation);
    }

    /// <summary>
    /// Reads, writes out and compiles what a slot is to serve - under the lock
    /// and away from the reactor, see the activation above.
    /// </summary>
    private async ValueTask<CompilationOutcome> BuildAsync(Slot slot, int stamp, BuildSettings settings, Func<IReadOnlyList<VersionFile>?> read,
                                                           CancellationToken cancellation)
    {
        var files = read();

        if (files == null)
        {
            return CompilationOutcome.Failed(slot.FeatureId == null
                ? $"Version {stamp} of this lambda does not exist anymore."
                : "The preview of this feature has nothing to serve anymore.");
        }

        // read at length from here on: not collected meanwhile, though a save
        // of the feature replaced what it was read from
        await Storage.ReadingAsync(slot.LambdaId, files);

        // what this version ships is written out before it is compiled, so the
        // handler it returns is serving the resources of the version going
        // online rather than whatever the last one left behind
        Materialize(slot, files);

        var name = slot.FeatureId is { } feature ? $"{slot.LambdaId}_f{feature}_{stamp}" : $"{slot.LambdaId}_{stamp}";

        var (lambdaId, featureId) = (slot.LambdaId, slot.FeatureId);

        var resources = Storage.GetResourceDirectory(lambdaId, featureId);

        // what the code reaches of the platform's: its resources, and what each
        // capability hands it, bound to this lambda - or to this feature's
        // copy of its data
        var bound = new Dictionary<string, object>
        {
            [LambdaSurface.Resources] = new LambdaResources(resources)
        };

        var scope = new DataScope(lambdaId, featureId);

        // only what it may use: nothing else is there to be named
        foreach (var capability in Capabilities.Installed.Where(c => settings.Grants(c.Id)))
        {
            if (capability.Compilation.Binding is not { } binding)
            {
                continue;
            }

            // one its owner switched off is there for the code that names it,
            // refusing every call - or answering as its contract says while off
            var handed = !settings.IsSwitchedOff(capability.Id) ? capability.Bind(scope)
                       : capability is ISwitchedOffBinding own ? own.SwitchedOff(scope, Capabilities.SwitchedOffReason(capability))
                       : SwitchedOff.For(binding.ContractType, Capabilities.SwitchedOffReason(capability));

            if (handed != null)
            {
                bound[binding.MemberName] = handed;
            }
        }

        var gate = CapabilityGate.Of(Capabilities.Installed, settings);

        // what configures a context of Entity Framework is generated where
        // there is a database to connect to, and handed over only there
        Action<DbContextOptionsBuilder, DbConnection>? context = gate.Members.Any(m => m.Name == LambdaSurface.Database) ? Provider.ConfigureContext : null;

        var request = new CompilationRequest(LambdaSource.Compiled(files), resources, Assemblies.DirectoryOf(lambdaId), name, true, settings,
                                             Provider.Binding, gate, _connections, bound, context);

        CompilationOutcome outcome;

        using var evicted = new CancellationTokenSource();

        _active[slot] = evicted;

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, evicted.Token);

            try
            {
                outcome = await CompileAsync(slot, stamp, request, linked.Token, evicted.Token);
            }
            catch (OperationCanceledException)
            {
                // given up on before its turn came, which says nothing about it
                Restore(slot);

                throw;
            }
        }
        finally
        {
            _active.TryRemove(KeyValuePair.Create(slot, evicted));
        }

        if (outcome.Success)
        {
            _broken.TryRemove(slot, out _);
        }
        else
        {
            Restore(slot);
        }

        return outcome;
    }

    private async ValueTask<CompilationOutcome> CompileAsync(Slot slot, int stamp, CompilationRequest request, CancellationToken cancellation,
                                                             CancellationToken evicted)
    {
        try
        {
            CompilationOutcome outcome;
            LoadedLambda? lambda;

            using (await Compiling.CompileAsync(cancellation))
            {
                (outcome, lambda) = await LambdaCompiler.CompileAsync(request);
            }

            if (!outcome.Success || lambda == null)
            {
                return outcome;
            }

            // its own code, which may block synchronously before its first await
            // or hang asynchronously: bounded by ExecutionTimeout on a separate
            // task so the caller and the slot are always released on time
            var invoke = Offload.Run(() => LambdaCompiler.InvokeAsync(lambda, request));

            await WaitAsync(invoke, slot, stamp, "start", cancellation);

            var handler = await invoke;

            var server = Servers.Require();

            using (await Compiling.PrepareAsync(cancellation))
            {
                var prepare = Offload.Run(async () => await handler.PrepareAsync(server));

                await WaitAsync(prepare, slot, stamp, "prepare", cancellation);
            }

            var broken = HandlerInspector.Inspect(handler);

            if (broken.Count > 0)
            {
                return CompilationOutcome.Failed(broken);
            }

            evicted.ThrowIfCancellationRequested();

            _deployed[slot] = new CompiledLambda(stamp, request.Settings, handler);

            Logger.LogInformation("Deployed {Slot} build {Stamp}", slot, stamp);

            return outcome;
        }
        catch (OperationCanceledException) when (evicted.IsCancellationRequested)
        {
            return CompilationOutcome.Failed("The deployment was cancelled because the lambda was stopped or deleted.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Logger.LogWarning(e, "Failed to deploy {Slot} build {Stamp}", slot, stamp);

            return CompilationOutcome.Failed(e.Message);
        }
    }

    /// <summary>
    /// Awaits a startup or preparation step up to <see cref="LambdaOptions.ExecutionTimeout"/>
    /// or cancellation, observing any fault that arrives after it was abandoned.
    /// </summary>
    private async ValueTask WaitAsync(Task task, Slot slot, int stamp, string phase, CancellationToken cancellation)
    {
        try
        {
            await task.WaitAsync(Options.ExecutionTimeout, cancellation);
        }
        catch (TimeoutException timeout) when (!ReferenceEquals(timeout, task.Exception?.InnerException))
        {
            Observe(task, slot, stamp);

            throw new TimeoutException($"The lambda did not {phase} within {Options.ExecutionTimeout.TotalSeconds:0} seconds.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Observe(task, slot, stamp);

            throw;
        }
    }

    private void Observe(Task task, Slot slot, int stamp)
    {
        _ = task.ContinueWith(
            failed => Logger.LogWarning(failed.Exception?.GetBaseException(), "Abandoned startup of {Slot} build {Stamp} faulted", slot, stamp),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    private async ValueTask<IDisposable> EnterSlotAsync(Slot slot, CancellationToken cancellation)
    {
        SlotGate gate;

        lock (_gatesLock)
        {
            if (!_gates.TryGetValue(slot, out gate!))
            {
                gate = new SlotGate();

                _gates[slot] = gate;
            }

            gate.Users++;
        }

        try
        {
            await gate.Semaphore.WaitAsync(cancellation);
        }
        catch
        {
            ReleaseSlot(slot, gate, entered: false);

            throw;
        }

        return new SlotTurn(this, slot, gate);
    }

    private void ReleaseSlot(Slot slot, SlotGate gate, bool entered)
    {
        if (entered)
        {
            gate.Semaphore.Release();
        }

        lock (_gatesLock)
        {
            gate.Users--;

            if (gate.Users == 0)
            {
                _gates.Remove(slot);

                gate.Semaphore.Dispose();
            }
        }
    }

    /// <summary>
    /// Writes the resources of what is being served back, after what was meant
    /// to replace it did not build.
    /// </summary>
    /// <remarks>
    /// The resources are written out before the code is compiled, because the
    /// code may read them while it builds its handler - so a deployment that
    /// fails has already replaced them, and the handler that is still online
    /// would serve the resources of code that never went online. A preview is
    /// deployed again and again while a feature is worked on, which made this
    /// a matter of course rather than a rarity.
    /// </remarks>
    private void Restore(Slot slot)
    {
        if (!_deployed.TryGetValue(slot, out var running))
        {
            return;
        }

        try
        {
            var files = Stored(slot, running.Stamp);

            if (files != null)
            {
                Materialize(slot, files);
            }
        }
        catch (Exception e)
        {
            Logger.LogWarning(e, "Failed to write back resources of {Slot}", slot);
        }
    }

    /// <summary>
    /// What a slot serves, built where it is not built yet.
    /// </summary>
    /// <remarks>
    /// Asked on every request a lambda or a preview serves, which nearly
    /// always finds it serving already - so that is answered first, and
    /// without anything made for building it: the delegate reading its files
    /// was made for every request, and used by almost none.
    /// </remarks>
    private ValueTask<IHandler> ResolveAsync(Slot slot, int stamp, BuildSettings settings, CancellationToken cancellation)
    {
        // what serves already, as the turn would find it (see IsDeployed)
        if (_deployed.TryGetValue(slot, out var existing) && existing.Stamp == stamp && existing.Settings.Covers(settings))
        {
            return new ValueTask<IHandler>(existing.Handler);
        }

        return BuildToServeAsync(slot, stamp, settings, cancellation);
    }

    /// <summary>
    /// Builds what a slot is to serve from what is stored for it, as a
    /// request found it not built yet.
    /// </summary>
    /// <remarks>
    /// What a lambda has online and does not build - its code used what its
    /// lambda may no longer use, the platform changed under it, its startup
    /// fails - is a problem of the operator's: said in the log as an error,
    /// with everything the compiler said, under the lambda's own name where
    /// a request or the warm-up is asking for it, and noticed as a problem.
    /// A preview is the agent's to fix, and not a problem.
    /// </remarks>
    private async ValueTask<IHandler> BuildToServeAsync(Slot slot, int stamp, BuildSettings settings, CancellationToken cancellation)
    {
        // the same thing failed a moment ago and nothing about it has changed:
        // compiling it again for every visitor would change nothing but the load
        if (_broken.TryGetValue(slot, out var breakage) && breakage.Matches(stamp, settings))
        {
            throw new LambdaBuildException(breakage.Message);
        }

        var outcome = await ActivateAsync(slot, stamp, settings, () => Stored(slot, stamp), cancellation);

        if (!outcome.Success)
        {
            var message = outcome.Diagnostics.Count > 0 ? outcome.Diagnostics[0].Message : "unknown error";

            var reason = $"The code of this lambda does not compile: {message}";

            _broken[slot] = new Breakage(stamp, settings, reason);

            if (slot.FeatureId == null)
            {
                Logger.LogError("Failed to build version {Version} of lambda #{LambdaId} as it is online:\n{Diagnostics}",
                                stamp, slot.LambdaId, Diagnostics(outcome.Diagnostics));

                Problems.Notice(ProblemNotices.Build(slot.LambdaId, stamp, outcome.Diagnostics));
            }

            throw new LambdaBuildException(reason);
        }

        if (slot.FeatureId == null)
        {
            Problems.Recover(ProblemKind.LambdaBuild, ProblemSubjects.Build(slot.LambdaId, stamp));
        }

        return _deployed[slot].Handler;
    }

    /// <summary>
    /// What a build said, a line each, as the log keeps it.
    /// </summary>
    private static string Diagnostics(IReadOnlyList<CompilationDiagnostic> diagnostics)
    {
        if (diagnostics.Count == 0)
        {
            return "  (nothing was said why)";
        }

        return string.Join('\n', diagnostics.Select(d => d.File is { } file
            ? $"  {file}({d.Line},{d.Column}): {d.Severity} {d.Id}: {d.Message}"
            : $"  {d.Severity} {d.Id}: {d.Message}"));
    }

    /// <summary>
    /// The files stored for a slot: those of the version, or the preview of
    /// the feature.
    /// </summary>
    private IReadOnlyList<VersionFile>? Stored(Slot slot, int stamp)
        => slot.FeatureId is { } feature ? Storage.ReadPreview(slot.LambdaId, feature) : Storage.Read(slot.LambdaId, stamp);

    /// <summary>
    /// Whether the slot serves this build already, compiled with settings
    /// that hold for these.
    /// </summary>
    /// <remarks>
    /// A build compiled without a capability serves where the lambda may use
    /// it as well: it compiled without, so it does not use it, and building it
    /// again would only run its startup again - which a lambda moved to a tier
    /// that allows more should not notice. The other way round it is built
    /// again, since code using what was taken away must stop
    /// (<see cref="BuildSettings.Covers"/>).
    /// </remarks>
    private bool IsDeployed(Slot slot, int stamp, BuildSettings settings)
        => _deployed.TryGetValue(slot, out var existing) && existing.Stamp == stamp && existing.Settings.Covers(settings);

    /// <summary>
    /// Writes the resources of what is being deployed into the directory it
    /// reads them from - <c>resources/index.html</c> as <c>index.html</c>.
    /// </summary>
    /// <remarks>
    /// Emptied first, so a resource dropped from a version stops being served
    /// rather than lingering because nothing overwrote it. Names were checked
    /// before they got here, and the path is resolved against the root again
    /// anyway - a file that would land outside is skipped rather than trusted.
    ///
    /// Copied from the store file by file, by the file system, so nothing of
    /// them passes through memory; and copied rather than linked, since what
    /// a lambda could write to there must not be what the store keeps.
    /// </remarks>
    private void Materialize(Slot slot, IReadOnlyList<VersionFile> files)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Storage.GetResourceDirectory(slot.LambdaId, slot.FeatureId)))
                 + Path.DirectorySeparatorChar;

        try
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }

            Directory.CreateDirectory(root);

            foreach (var file in files)
            {
                // the code is never served, so it never reaches the
                // directory anything is served from
                if (!file.IsResource)
                {
                    continue;
                }

                var path = Path.GetFullPath(Path.Combine(root, LambdaSource.WithinResources(file.Name)));

                if (!path.StartsWith(root, StringComparison.Ordinal))
                {
                    Logger.LogWarning("Skipped resource {Name} of {Slot} outside its directory", file.Name, slot);

                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);

                file.CopyTo(path);
            }
        }
        catch (Exception e)
        {
            // a lambda that ships nothing is still a lambda; failing the whole
            // deployment because a file could not be written would be worse
            Logger.LogWarning(e, "Failed to write resources of {Slot}", slot);
        }
    }

    public void Evict(long lambdaId) => Drop(new Slot(lambdaId, null));

    public void EvictAll(long lambdaId)
    {
        foreach (var slot in _deployed.Keys.Concat(_broken.Keys).Concat(_active.Keys).Where(s => s.LambdaId == lambdaId).Distinct().ToList())
        {
            Drop(slot);
        }
    }

    private void Drop(Slot slot)
    {
        if (_active.TryGetValue(slot, out var inflight))
        {
            Cancel(inflight);
        }

        _broken.TryRemove(slot, out _);

        if (_deployed.TryRemove(slot, out _))
        {
            Logger.LogInformation("Undeployed {Slot}", slot);
        }
    }

    private static void Cancel(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the build finished and disposed its token just before eviction
        }
    }

    public void EvictPreview(long lambdaId, long featureId) => Drop(new Slot(lambdaId, featureId));

    public void Dispose()
    {
        foreach (var inflight in _active.Values)
        {
            Cancel(inflight);
        }

        _active.Clear();
        _deployed.Clear();
        _broken.Clear();

        _connections.Cut();
    }

    #endregion

    /// <summary>
    /// Ref-counted per-slot lock, removed as soon as the last caller leaves it.
    /// </summary>
    private sealed class SlotGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int Users;
    }

    private sealed class SlotTurn(DeploymentService service, Slot slot, SlotGate gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                service.ReleaseSlot(slot, gate, entered: true);
            }
        }
    }

    /// <summary>
    /// Where a built handler is kept: the lambda itself, or the preview of one
    /// of its features.
    /// </summary>
    private readonly record struct Slot(long LambdaId, long? FeatureId)
    {
        public override string ToString() => FeatureId is { } feature ? $"feature #{feature} of lambda #{LambdaId}" : $"lambda #{LambdaId}";
    }

    /// <summary>
    /// What is online, as it was when it failed to build.
    /// </summary>
    /// <remarks>
    /// Believed for a minute and then tried again, since a snippet can fail
    /// on something outside itself - a service it calls while it starts up
    /// being down - that mends without anybody deploying anything.
    /// </remarks>
    private sealed record Breakage(int Stamp, BuildSettings Settings, string Message)
    {
        private readonly DateTime _noticed = DateTime.UtcNow;

        public bool Matches(int stamp, BuildSettings settings)
            => Stamp == stamp && Settings == settings && DateTime.UtcNow - _noticed < TimeSpan.FromMinutes(1);
    }

}
