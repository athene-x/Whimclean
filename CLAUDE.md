# Athenex.Whimclean

Public .NET building-block library for Clean Architecture apps, published to nuget.org as `Athenex.Whimclean.*` (MIT). Every package shares one `<Version>` in `Directory.Build.props` and targets `net10.0;net11.0`.

## Commands

```sh
dotnet build Athenex.Whimclean.slnx
dotnet test Athenex.Whimclean.slnx
dotnet pack Athenex.Whimclean.slnx -c Release   # runs package validation, output in artifacts/
```

After every change run the full build and the full test suite on the slnx, not one project.

## Layout

- `src/<Package>` and `tests/<Package>.Tests`: one test project per package. Projects whose name ends in `.Tests` are test projects (not packable).
- The tiers are the solution folders in `Athenex.Whimclean.slnx`. **Foundation** (Domain, Application, Multitenancy.Abstractions, Infrastructure) never references an extension. Extensions only reference inward.
- Each package has its own `README.md` (packed into the nupkg) and `README-TH.md`. The root also has `README.md` and `README-TH.md`.
- `docs/`: upgrade guides and setup guides, English and Thai pairs (`*.md` and `*-TH.md`).

## Public API and versioning

- `EnablePackageValidation` compares every pack with `PackageValidationBaselineVersion` (the latest published `x.y.0`). A breaking change to the public API fails the pack.
- Do not break the public API in a minor or patch release. If a break is really needed, stop and ask: it needs a major version, a new baseline and an upgrade guide in `docs/`.
- Never move the baseline, add `CompatibilitySuppressions.xml` or turn off validation just to make a pack pass.
- New public types and members need XML doc comments (`GenerateDocumentationFile` is on).
- Type and member names and doc comments stay generic: no `Whimclean` prefix (namespaces and package ids keep `Athenex.Whimclean`).
- Release notes go in `<PackageReleaseNotes>` in the csproj of each package that changed, in the form `x.y.z: ...`.

## Documentation

- When a README or doc changes, update the English and the Thai file together.
- Keep README examples compiling against the current API.

## Design decisions to keep

- Soft delete fails closed: hidden everywhere through the global query filter; references still resolve via `IncludeSoftDeleted`.
- `IActivatable` fails open: never add a global filter for it; front-facing queries opt in with `WhereActive`.
- `FilterTerm` values are stored verbatim (no trimming).
- The in-process domain-event dispatcher is sequential and fail-fast.
- There is no outbox: domain events are dispatched in process after the save, at most once.
- The library stores no users, credentials or tokens.

## Commits and releases

- Commit messages: lowercase, imperative, `feat:` or `fix:` only. No `Co-Authored-By` trailer.
- A release is a `v<Version>` tag push; `.github/workflows/release.yml` builds, tests, packs and publishes to nuget.org with Trusted Publishing. Never push tags, run `dotnet nuget push` or publish packages: the maintainer does releases.
