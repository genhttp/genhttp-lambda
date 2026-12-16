# Capability surfaces

Read whole before changing what of a capability a lambda may reach: the contract (`CapabilitySurface`, `CapabilityClaim`), the surface of a built-in capability or the enterprise sample's, how the guard judges them (`SurfaceGuard`, `SymbolKey`), what the platform checks as it starts (`SurfaceCheck`), or `Chooses` wherever it is shown. Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change. Read [capabilities.md](capabilities.md) and [guard.md](guard.md) with it.

## What a surface is

- **Every capability describes its surface (owner)**
  (`CapabilityCompilation.Surface`). Its own assemblies - those it hands
  the compiler and its contract's - are handed only to a lambda granted it,
  and of them the surface says what lambdas may use: an assembly whole only
  where every public type in it is meant for lambdas, otherwise its
  namespaces (that namespace, not those below it) or its types (with their
  nested types). Its contract is always part of it.
- **A claim is what of the assemblies every lambda has belongs to a
  capability** (`CapabilityClaim`: namespaces, types, members by overload):
  refused to a lambda that may not use the capability; granted, judged as
  anything else. Connectivity claims the mail client, the resolvers of XML,
  GenHTTP's `WebResource`, `FromWeb` and a bearer issuer, and every reader
  of XML or a data set that takes an address; the agent its namespace among
  the contracts. A contract every lambda has (`ILambdaDatabase`) is claimed
  by its capability without being named.
- **A capability only narrows (owner)**: the platform's policy is asked
  first and holds inside every surface; `Refused` takes members out of what
  a surface offers or claims. Nothing a capability declares allows what the
  platform refuses.
- **What the lambda chooses is said (owner)**: a capability through which a
  lambda's code chooses what it reaches says what (`Chooses`, completing
  "the lambda's code chooses …") - connectivity which servers and
  what it sends them, the agent what it is asked. `read_capability`, `GET
  …/capabilities/{id}`, a lambda's capabilities and the panel's decision
  show it; the panel's dialog says it for any capability, never one by id.

## Decided by identity

- **Surfaces decide `LAMBDA0004` - `LAMBDA0003` for connectivity - never
  `LAMBDA0001` (owner)** (`SurfaceGuard`, asked by `HostGuard` after its
  policy, on every reach): a claim of a capability withheld, said with what
  it is and its request hint; a type of a granted one's own assemblies its
  surface does not offer; a member it refuses. Where the platform refuses
  what a withheld capability claims (XML loaded from an address, which may
  be a file), both are said - asking alone would not do.
- **On what the code resolves to (owner)**: a type by its full metadata name
  and assembly, a member overload by overload, one spelling for reflection
  and the compiler (`SymbolKey`); an import by the namespace it resolves to.
  `SyntaxGuard` leaves the contracts' namespaces and `FromWeb` to it.
- The author's `using` lines are mapped onto their own lines
  (`SourceBuilder`), so what is said of one is said where it was written.

## Checked as the platform starts

- **A surface that is wrong keeps the platform from starting (owner)**
  (`SurfaceCheck`, from the registry), saying what and of which capability:
  an assembly, namespace or type offered that is not its own or names
  nothing; a claim inside a capability's assemblies (its own included:
  offer it) or on a namespace with no public type; anything two claim; a
  refused member it neither offers nor claims; a contract that hands over -
  through any member, to any depth into what is its own or claimed - a type
  of another capability, one its surface does not offer, or one the
  platform refuses wherever it turns up, naming the member.
- **Every entry resolves to what lambdas compile against**
  (`EverySurfaceResolves…`: the built-ins and the tests' host capability),
  as the policy's entries do.

## What a host declares

The enterprise sample is the template (`Acme.Colleagues`, offered whole;
nothing claimed or chosen). A host's capability declares its own assemblies,
its contract's an assembly of its own; what of them lambdas may use, as
narrowly as it can; what it claims of what every lambda has - a client .NET
ships, a module of GenHTTP's - where that is what it governs; the members to
refuse; and `Chooses` where the lambda decides what it reaches through it.

## The built-in surfaces

- **database**: its client library, whole (`DatabaseBinding.Assemblies`);
  the policy keeps a lambda on the connection it is handed (guard.md).
- **workspace**, **secrets**: their contracts.
- **connectivity**: the assemblies of .NET that only connect, withheld
  without it and offered with it but for `System.IO.Pipes` and
  `System.Net.NetworkInformation`, which reach the machine; its claims as
  above. Listening, the machine's sockets and a mail client writing files
  stay the policy's, refused with it too. Chooses which servers.
- **agent**: claims `GenHTTP.Lambda.Capabilities.Agent`; chooses what the
  agent is asked.

## Beside the platform's list

- What every lambda may use of .NET is the platform's list
  ([guard.md](guard.md), What a lambda may use); what a capability's own
  assemblies hold and what it claims is not on it but decided here
  (`SurfaceGuard.Decides`), so a capability assesses its own surface and
  the list never names it.
- The editor offers what the code may name of either, by identity
  (`HostGuard.Offers`): a capability's surface for the lambda the code is
  of, and nothing it would refuse.
