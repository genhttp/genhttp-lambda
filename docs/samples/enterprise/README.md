# GenHTTP Lambda in an organization

A sample host, not an edition: how an organization puts the platform's
components together with the integrations it chose - here every database in
PostgreSQL - and a capability of its own - its staff directory - written into
`Program.cs` rather than read from the environment.
Whoever builds an installation like this knows what it runs on, so nothing is
configurable: change the values in the code.

The two editions are fixed and published as images: genhttp.dev, and the
community edition (`genhttp/lambda`), which keeps everything on its own disk -
SQLite, the files, the log - with no variable to choose otherwise. This one is
the place for what they do not offer. Its image is built here and never
published: an organization builds its own from it.

## Run it

With Docker, from this folder:

```bash
docker compose up -d --build
```

The first build takes a few minutes: it builds the front ends and the server
in the image. Then open <http://localhost:8080>, and the panel at
<http://localhost:8080/admin> with the password `change-me`. The panel's
**Integrations** section shows the records, the analytics and every app's
database in PostgreSQL; the apps' code, their files and the key of their
secrets are in the volume `lambda-data`.

## A capability of its own

Apps may use what the platform brings - a database, files, secrets,
connecting to other servers - and what an organization adds: here its staff
directory, which an app's code reaches as `Colleagues`:

```csharp
var designers = await Colleagues.FindAsync("design");
```

- `Colleagues/` is the contract apps are compiled against (`IColleagues`,
  `Colleague`), a project of its own: an app sees the contract and nothing
  of what implements it.
- `StaffDirectory.cs` is the directory as the host reaches it - a few
  made-up people here, an LDAP server or Microsoft Graph in a real
  installation. `Program.cs` registers it in the host's services, which it
  hands to the platform (`.Services(...)`).
- `ColleaguesCapability.cs` describes it to the platform: its name and what
  it does, in the words of developers and of people who build without code;
  what each tier allows by default - every tier with owners asks the
  operator, since it is about people; what apps are compiled with; what
  agents are told; and what an exported project carries. It takes the
  directory from the host's services as it is built.
- An app may not use it until the operator allows it: its owner, or the
  agent working for them, asks with a purpose in the editor or over MCP, and
  the operator decides in the panel (**Requests**, or a rule per tier under
  **Capabilities**). Until then code that names `Colleagues` does not
  compile, and the refusal says how to ask.
- There is no package feed in this sample, so an app's download or clone
  carries the contract as source, with a stand-in
  (`Export/LocalColleagues.cs`) that reads its colleagues from the JSON file
  the variable `COLLEAGUES` names, or makes three up. An organization with a
  feed would name its package instead.

## Make it yours

- **The database**: the connection in `Program.cs`, as Npgsql reads it - the
  server `postgres` of `docker-compose.yml` as it is. `PostgreSqlDatabase.Create(...)`
  also takes `.RolePrefix(...)`, what the role of every app is called before
  its id (`lambda` by default), and `.PoolSize(...)`, the connections an app
  keeps open at most (10). [docs/postgresql.md](../../postgresql.md) has
  what the user needs, what is kept where and what differs from SQLite.
- **The options**: `LambdaOptions` - the address, the panel's password, the
  data directory, whom the installation is for, its terms and the defaults of
  its tiers.
- **The other integrations** - the files, the secrets, the log, the agent - go
  on the platform's builder the same way (`.Files(...)`, `.Secrets(...)`,
  `.Log(...)`, `.Agent(...)`); left out, they are the platform's own.
- **The image**: `Dockerfile` is kept plain - the runtime with a shell, the
  server as the user `app`. The editions' images
  (`Hosts/Community/Dockerfile`) show what a hardened one
  takes: a chiseled runtime, a health check, the version passed in. Outside this
  repository, replace the project references in `GenHTTP.Lambda.Enterprise.csproj`
  with `PackageReference` entries for the same `GenHTTP.Lambda.*` NuGet packages.
