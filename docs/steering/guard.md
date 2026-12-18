# The code guard

Read whole before changing what a lambda may reach as it compiles (`CodeGuard`, `FeatureGuard`, `SyntaxGuard`, `CodeReach`, `HostGuard`, `ConnectivityGuard`, `DatabaseGuard`, `WaitingGuard`, `ReferenceProvider`, `GuardTests`) - and before handing lambdas an assembly, a module or a type, or adding a member to what a request, the environment or a capability leads to. Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change.

## What it is

- **Governance, not a sandbox (owner).** Lambdas run in the server's
  process; the guard raises the cost of misbehaving and is never described
  as isolation. What a lambda may not use is not handed to the compiler
  where it can be left out (`ReferenceProvider`, `CapabilityGate`); the
  guard refuses the rest as it compiles.
- **Decided on what the code resolves to, never on how it is written
  (owner).** Every decision is made on the symbols the compiler bound in the
  lambda's compilation: `var`, a target-typed `new()`, `global::`, an alias,
  an extension method called either way, a name of the author's own that
  shadows another - each gets the verdict of what it resolves to. A type the
  lambda declares is its own whatever it is called, and never taken for the
  one it is named like. A name list deciding what is allowed is a bypass
  waiting to happen (`var File = 0;` went around the first guard).
- **One account of what code reaches** (`CodeReach`): an operation walk over
  the author's code - what the line directives map onto their files; the
  scaffolding is the platform's. Every member reached and the type it is
  reached on, operators and conversions, what the compiler calls without a
  name (`foreach`, `await`, `using`, `with`, patterns), the type of every
  expression and what it is used for, every type a declaration names (the
  reference lists them). `HostGuard` judges it.
- **`SyntaxGuard` reads the text before anything compiles**, for early
  messages. It may refuse more, never allow; a rule only it holds is moved
  onto the account - connectivity's names, the database, waiting,
  `CapabilityUse` are next.
- **Fail closed**: what the compiler bound to nothing the account can
  classify while the code compiles otherwise is refused. What does not
  compile is left to the compiler, which says what is wrong.

## Not available on this platform (owner)

- **A feature lambdas do not need that widens what the guard must
  understand is not available**: preprocessor directives of any kind,
  `dynamic`, unsafe code (pointers, function pointers, `stackalloc`,
  `fixed`), `extern`, `__arglist` and its kin, `using` aliases and `using
  static`, attributes of the assembly or the module. Refused for what it is,
  never judged for what it would reach - by its syntax (`FeatureGuard`, on
  the author's files as parsed, even where they do not parse), `dynamic` on
  the account - as `LAMBDA0001` saying so and what to use instead; listed
  in the guide and `AGENTS.md`. A directive could move code out of what the
  account judges, which is what maps onto the author's files.
- **Nor what a project takes and a lambda's files cannot hold**, refused
  the same way: `global using` (every file is compiled inside the lambda's
  namespace), a namespace in `lambda.cs`, one named after a namespace the
  code compiles against (`System`, which it would hide) **(open)**.
- **Nullable annotations are on in every lambda** (`Annotations`, without
  nullable warnings), since `#nullable` is not **(open)**; a clone builds
  the same ([publishing.md](publishing.md)).

## What a lambda may use (owner)

- **Types and namespaces are an allow-list, members a deny-list**
  (`HostGuard.Available.cs`): what nobody assessed is not available,
  however harmless. Whole: the assemblies a lambda is built on (GenHTTP,
  Entity Framework, Evolve, the contracts, the database's client) and the
  namespaces all of which is fine - that namespace, not those below it.
  Type by type: those only some of which is (`System`, `System.IO`,
  `System.Threading`, cryptography, …); a type .NET adds to one fails the
  tests until it is listed or refused as considered (`Unlisted`). Within
  it, what the next section names is refused, per overload and accessor.
- **Asked of what the code names and calls** - a type, a member's owner, a
  generic argument - not of an expression's type; what a type inherits is
  judged by the type it is reached through (a connection disposed of as
  the `Component` it derives from). A capability's own assemblies and what
  it claims are its surface's ([surfaces.md](surfaces.md)).

## What it refuses (`HostGuard`)

- **Reflection, however it is come by**: what reflection hands out
  (`System.Reflection`, runtime handles, `IServiceProvider`) is refused as
  the type of any expression; of `Type` only what describes it; `object.GetType()`,
  `Activator`, `CryptoConfig`, `Create(string)` algorithms, `RuntimeHelpers`,
  `DynamicInvoke`; a delegate never becomes `object`.
- **Direct serialization libraries**, kept out of the references or refused
  (which, in the reference), pointing to `Serializer` (`ILambdaSerialization`):
  hardened defaults, types validated as it runs (`SerializationTypeGuard`).
- **The host**: `Environment`, `AppContext`, `AppDomain`, `GC`, threads,
  named handles, `System.Diagnostics`, `Microsoft.VisualBasic`, native code
  and memory (`InteropServices`, `Unsafe`, pointers), the attributes that
  change loading and calling (module initializers, unsafe accessors,
  interceptors, method and collection builders).
- **Files of the host through any API that takes a path or an address**:
  `File` and its kind; `Path` but for its work on strings (`Assessed`, an
  allow-list within a refused type); the overloads whose first parameter is
  a path, a file, a URI or a directory by its name (which, in the
  reference). `DataSet`/`DataTable` XML methods are refused altogether.
- **What every lambda shares**: writing a static property or field, or
  subscribing to a static event, of a type not the lambda's (the default
  culture, `TaskScheduler.UnobservedTaskException`); `Console.SetOut` and the
  console's streams; `ArrayPool<T>.Shared`, which hands out what other
  requests used (`ArrayPool<T>.Create()` is the lambda's own);
  `Encoding.RegisterProvider`, `UriParser.Register`; a socket's
  `DisableWriteSynchronization` (see reference).
- **The server behind a request**: an `IServer` is read for `Running`,
  `Development`, `Version` and `ServerEngine`, or handed on as itself (a
  handler's `PrepareAsync`), and an `IEndPoint` for what describes it -
  nothing else; never their handler, properties, logging or end points.
  A request, the server, its end points and property bags never become
  `object`, are never kept by a type of the lambda's and are never the
  argument of a generic method not GenHTTP's: a serializer reading public
  getters walks from them into the platform.
- **Databases of its own**: the connection string, another database, what
  makes or clones a connection (the reference lists it), beside
  [data.md](data.md). Evolve reads the lambda's resources only: made with
  its `Locations`, each `Resources.Root` and a relative path without `..`,
  set nowhere else (`DatabaseGuard.InspectMigrations`); its loader of files
  is refused.
- **Listening and sockets of the machine**, even where the lambda connects:
  listeners, `Bind`/`Listen`/`Accept`, a port taken by `UdpClient`, Unix
  domain sockets, `SocketAddress`, a socket made of a handle.
- **What reflection makes and fills of what it is handed**: a serializer
  given a type, `new T()`, GenHTTP binding handler arguments - what it could
  make or set is judged as if written, to any depth, through the lambda's
  types, enums, abstract types, interfaces and populated collection elements
  (`HostGuard.Making.cs`; see reference). A value converted to a type that
  hides what could be filled of it is judged there unless a `Keeping`
  constructor takes it.
- **What a capability claims** (`SmtpClient`, `FromWeb`) is `LAMBDA0003`
  or `LAMBDA0004`, after the policy - [surfaces.md](surfaces.md).
- **The scaffolding**: what the platform generates around the code is
  unreachable but for its properties (`Workspace`, `Database`, the
  capabilities' members) and `UseDatabase`; its fields are not.
- A refusal is `LAMBDA0001`, on the author's line, naming what was reached
  and why, and saying so where it was reached without being named.

## The corpus

- **Every bypass found becomes an entry of the corpus before it is fixed
  (owner)** - `GuardTests`: refused (with `LAMBDA0001` at a line of the
  code), accepted, and connecting (`LAMBDA0003` without connectivity,
  compiling with it). Every false positive found becomes an accepted entry
  in the same way. The corpus is run whole and reports every entry it gets
  wrong at once.
- **Every entry of the guard's lists resolves** to what lambdas compile
  against, and every type of a namespace listed type by type is assessed
  (`EveryEntryOfThePolicyResolves…`): one naming nothing refuses nothing. What no lambda is handed is `ReferenceProvider`'s to keep out;
  interceptors need a feature of the compiler never switched on.
- **Before a guard that refuses more is released, the lambdas online are
  judged by it**: `InstalledLambdasTests`, run by the operator (see
  reference), compiles every version online with every capability granted
  and writes what it refuses. False positives are fixed before the release.

## What stays reachable

The threat model: what a lambda can still do, and why that is accepted.

- **I/O through what it is given**: its database (SQL included - on SQLite
  the authorizer refuses `ATTACH`, `VACUUM INTO` and the directory pragmas;
  on PostgreSQL its role reaches its own schemas), its workspace and
  resources (both refuse paths leading out of them), and - where it may
  connect - other servers, internal ones of the installation among them
  (the build agent, a cloud's metadata address). The operator grants
  connectivity knowing that.
- **Callbacks**: the platform and GenHTTP call what a lambda overrides
  (handlers, concerns, streams, `ToString`); that code is the lambda's and
  judged as such.
- **Serializers reuse what a value holds and fill it by what it turns out
  to be**: the guard follows declared types - what a setter holds, what a
  type of the lambda's holds without one - not what a framework type holds
  without a setter, nor a value whose declared type already shows what
  could be filled of it but is a more dangerous type at run time.
- **Serializers read public getters**: what they make and set is judged
  (above), and the guard keeps a request, the server and delegates from
  them, but an object of the lambda's holding a closure
  that captured a request is not followed. No public getter of what a
  request, the environment or a capability leads to may hold options,
  services or keys - `LambdaPlatform.Options` is reached by nothing a lambda
  holds, and must stay so.
- **`IRequest.Properties`** holds the platform's record of the request
  (the lambda resolved, the visit) - the lambda's own.
- **Resource exhaustion**: memory, threads of the pool, CPU, the time a
  request holds a reactor - limited by quotas where there are any, not by
  the guard.
- **Exceptions and stack traces** name the platform's types and paths of
  the host; they are what a lambda's log shows anyway.
- **Versions built before a tightening** are not judged again until rebuilt;
  after a restart every version is compiled by the running guard on its first
  request, and one refused answers 500 (retried a minute later) without being
  deleted or rolled back.
- **The first pass's limits on namespaces** are still decided by name (a
  qualified `System.Diagnostics.CodeAnalysis` is refused); what reaches the
  host is decided on the account.
