# Capabilities

Read whole before changing what a lambda may use beyond its own code: the contracts it compiles against (`GenHTTP.Lambda.Capabilities`, `API/Capabilities`), what describes a capability (`ICapability`, `IStatefulCapability` and their records in `GenHTTP.Lambda.Api`), who decides about one (`Services/Capabilities`: `CapabilityRegistry`, `CapabilityRules`, `CapabilityService`), what a lambda is compiled with (`CapabilityGate`, `WithheldDiagnostics`, `LambdaSurface`, `BuildSettings`), what an export carries of them (`ExportedCapability`, `ProjectPacker`), and what happens to their data (`DataService`, `FeatureDataCopier`, `LambdaRemoval`). Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change. Decided in #264.

## What a capability is

- **Integrations are the platform's; capabilities are the lambdas' (owner).**
  An integration keeps something for the platform (the database, the files,
  the secrets). A capability is what a lambda may use - the database, the
  workspace, the secrets, connecting to other servers, or a system of the
  organization that runs the installation - and describes itself so the
  platform can show it, decide about it, compile with it and export it
  without knowing it: `Info`, `Compilation`, `Export`, `Guide`, `Bind`.
- **Built in: `database`, `workspace`, `secrets`, `connectivity`, and
  conditionally `agent` (owner).** Resources are no capability; `agent` is
  stateless, installed iff `Tasks != null`, with host tier overrides via
  `LambdaOptions.CapabilityDefaults`.
- **A host adds one in its code** - `.Capability(X.Create(...))` on the
  platform's builder, built once as it starts (`CapabilityContext`). No
  variable adds or removes one. A capability has no `PrepareAsync` and is not
  disposed **(owner)**: what it holds lives as long as the platform.
- **Refused as it is installed, not as a lambda runs into it.** The registry
  stops the start where a capability would break lambdas: an id that is no
  id; a member that is no identifier, is reserved, or is hidden by a
  namespace a lambda imports (other files reach members through a using
  static, where a namespace comes first); a contract that is no interface or
  lives in an assembly of GenHTTP's, the host's or the framework's; anything
  claimed twice; a member without `LocalSetup`; a file the packer writes
  itself; `BuiltIn` on one not the platform's.
- **What a capability exports is read when a project is packed**, not held
  as long as it is installed.

## Who decides

- **Two decisions (owner).** Whether a lambda may use a capability - the
  grant - is the operator's or its tier's. Whether a capability that keeps
  data is switched on - the activation - is its owner's or an agent's.
- **A rule per tier: Allow, Ask or Deny (owner)** (`CapabilityRule`, a row
  `capabilities.{id}.{tier}` in `settings`, named by `CapabilityRuleNames`,
  held in memory). A decision about the lambda (`capability_grants`) comes
  first. A rule nobody saved is the capability's default, and without one
  Deny: **privileged capabilities fail closed (owner)**.
- **Demo and System have no owner to ask (owner):** Ask reads as Deny there,
  and saving it is refused (`TierPolicy.Asks`).
- **Granted** means allowed for the lambda, or nothing decided and its tier
  allows it. A request or a decline is not granted, nor is a capability the
  host no longer installs.
- **On by default comes with the grant**: on is switched on, or nobody
  switched and it is `EnabledByDefault` and granted (`ICapabilityRules.IsOn`),
  for the census, `uses`, a draft's copy and every door. The build's
  switches read the row or the default alone, so a later grant rebuilds
  nothing. **What came on stays on when the grant goes**: before a rule
  leaves Allow, a tier changes or the operator declines or withdraws, an
  activation without a time is written (`KeepDefaultsAsync`).
- **A rule that comes to Allow answers who asked** (`AnswerRequestsAsync`),
  as a tier change does; a decline stands.
- **Writing needs the grant, keeping does not**: an upload, a folder, a
  secret, a row check it (`RequireGrantedAsync`); reading, downloading,
  deleting and switching off do not. The editor says why it is read-only.
- **Switching off deletes, so only the owner does it; withdrawing a request
  is the owner's too (owner).** Taking a grant away - a rule, a decision, a
  tier - never deletes: the owner can still read, export and delete what was
  kept **(owner)**. A capability the host removed degrades gracefully: its
  rows stay in the records and are passed over.
- **A capability denied in every tier is disabled**: left out of what agents
  and owners are told - lists, the guide, a refusal naming those there are.
  Named, it is still read: a lambda may have it from before.

## The doors

- **`enable_capability` and `request_capability` are the doors (owner)**, in
  MCP and REST alike (`…/capabilities/{id}`, `…/capabilities/{id}/request`):
  they replaced `enable_data` and `request_connectivity`, with no shims.
  `read_capability` (`GET /capabilities/{id}`) reads any installed one
  without a lambda or a grant - an agent reads it before asking.
- **Where each stands is read, not guessed (owner)**: `read_lambda`,
  `create_lambda` and `GET …/capabilities` answer with one entry a
  capability: `Active`, `Available` (granted, switched off), `Requestable`,
  `Pending`, `Denied`, `Unavailable` (`CapabilityState`). An unavailable one
  names the tiers that have it, told apart from one no tier offers - which is
  not listed unless the lambda has it from before. The operator's note, the
  request hint and what it holds go with it. An entry to an agent says only
  what applies, a next step only where the code and the standing do not fit.
- **Switching on needs the grant; switching off does not**: what was kept is
  the owner's to delete, granted or not. A capability that keeps nothing has
  nothing to switch.
- **A run of the installation's agent never switches off or takes a request
  back** - refused at both doors (`AgentRequests.OwnersOnly`, the tool).
- **Never pretend (owner)**: agents say what needs the operator's permission
  and offer to ask, with the user's yes - in the guide, the MCP instructions,
  the build agent's brief and `AGENTS.md`, worded alike.
- A request is recorded by the capability's id, and so is what a run waits
  for (`RunBlocker`, `capability` and the name an owner reads) and the step
  that asked (`capability`). The pages say a built-in in their own words and
  an installation's own by the name its host gives it - never an id to an
  owner. Runs kept from before name `connectivity` instead, which the pages
  still read.

## Compiling

- **A lambda is compiled with what it may use, and nothing else (owner)**:
  the members, namespaces and assemblies of its granted capabilities
  (`CapabilityGate`). What it may not use is not there to be named - refused
  as it compiles, never filtered as it runs. Governance, not a sandbox.
- **The static names stay (owner)**: `Database.*`, `Workspace.*`, `Secret.*`,
  `Resources.*`, `Agent.*` (auto-importing `GenHTTP.Lambda.Capabilities.Agent`
  when granted), and SQLite for old code. Existing lambdas compile unchanged.
- **Said, not left to the compiler**: a name, namespace or type of a
  capability withheld is reported as `LAMBDA0004` with the capability, what it
  is and its request hint. Connectivity keeps `LAMBDA0003` from the code
  guard, which also refuses what fetches on the code's behalf.
- **Part of the build** (`BuildSettings`: the grants, and the capabilities
  switched off). Granting more does not build what is online again; taking
  one away, or switching one, does on the next request.
- **What a lambda compiles against is listed, never the process minus a
  list** (`ReferenceProvider`): .NET - beside the core library, or the runtime
  pack a self-contained host's deps file names - and what GenHTTP's API, the
  modules of `ModuleCatalog`, the contracts, EF Core, Evolve and the bound
  database client need in turn. Whatever else the process has - the host, its
  clients of other systems, ASP.NET Core, another platform's capabilities -
  is no lambda's. A capability's assemblies come through the gate where it is
  granted, and only those it names: `Compilation.Assemblies` lists every
  assembly whose types lambdas see.
- **Switched off, a capability is still there to be named**: a stand-in
  refuses every call saying why and how to switch it on, unless it answers as
  its contract says while off (`ISwitchedOffBinding`, internal: secrets say a
  secret does not exist, as code before capabilities relied on).
- **A binding that leads to the platform or the host lets go** as its
  platform is disposed (`ISeverable`, public in `GenHTTP.Lambda.Api`): a
  lambda that kept it in a field of its own must not keep either alive.
- The editor's tooling (completion, definitions, colors) compiles as a check
  would, with what the lambda may use (`CodeSurface`, asked of the lambda).

## The contracts and exports

- **`GenHTTP.Lambda.Capabilities` is a package of its own (owner)**: the
  contracts lambdas compile against. An export of a release build references
  it (`LambdaContractsPublished`, set by `release.yml` only); any other build
  writes their sources into `Platform/Contracts/`. The tests build both.
- **No package of local implementations (owner)**: a project carries what
  implements a capability as source in `Platform/Capabilities/`, or
  references the packages the capability names, and sets its member to the
  capability's `LocalSetup` in `LambdaEnvironment`.
- **The enterprise sample is the template for a host's own**
  (`docs/samples/enterprise`, a staff directory reached as `Colleagues`): its
  contract a project of its own, what it wraps taken from the host's
  services, asked for in every tier with owners, exported as source. A
  change to what a host's capability says or must do is tried there.
- **Whether code uses a capability is one rule** (`CapabilityUse`), for what
  an owner is told and what a download carries: its member, a type of its
  own - imported for every file, so named bare - or a namespace, read off
  each file's parsed tree; comments and strings name nothing, an
  interpolation does.
- **A download carries the capabilities its code uses; a clone carries every
  one installed (owner).** A push is the gate: it refuses what the lambda may
  not use and says to ask first. A capability installed after a commit is
  missing from that commit's tree until the next - accepted, since it is
  announced to agents through the guide and the API **(owner)**.

## Data

- **The services go through the capabilities, never a kind by hand**:
  switching on (`ActivateAsync`), switching off (`DeactivateAsync`, the copies
  of the features with it), a draft's copy of those switched on
  (`CopyAsync`), dropping a draft's copy of every one (`DeleteScopeAsync`),
  and a deleted lambda's data once its record is gone (`DeleteAllAsync`).
- **A copy that fails refuses the draft**: a draft without its copy would
  work on the lambda's own data. Removing a copy or a deleted lambda's data
  goes on past a capability that fails, logged as an error - nothing could
  ask again.
- **One allowance for a lambda's data per tier, shared by what keeps it
  (owner)** - its database and its workspace - with an override of the
  operator's per lambda (`lambdas.data_bytes`), read through
  `IDataAllowance`, never by a vault.
- **What a capability keeps is described by it** (`UsageAsync`: used, items,
  room, at most): the editor's data sections ask every stateful one alike,
  never a kind by hand. Asked while on, or off but granted (the room); never
  where neither - it may reach the host's system. Counts only while on.
