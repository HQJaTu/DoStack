# Developing DoableStack

The short version for people working on the code. The full picture is in [CLAUDE.md](CLAUDE.md) (code layout, coding rules), [spec/SPEC.md](spec/SPEC.md) (the specification and decision log) and [spec/TODO.md](spec/TODO.md) (current state).

## Build and test

You need Windows and the .NET 10 SDK. In PowerShell, from the repository root:

```powershell
dotnet test
dotnet run --project src/DoableStack.App -- --replace
```

`--replace` takes over from a running DoableStack, including an installed one. To build the MSI: `./build/Build-Msi.ps1 -Version 1.2.3`. Package sources come from `NuGet.config` (nuget.org only).

## Making a change

1. Work on a branch. `main` is protected: nobody pushes to it directly, admins included.
2. Open a pull request to `main`. CI runs the tests, builds a test MSI (`0.0.<run number>`, kept as the run's artifact) and runs a [SonarQube Cloud](https://sonarcloud.io/project/overview?id=HQJaTu_DoableStack) analysis, which comments on the pull request. Its quality gate (*SonarCloud Code Analysis*) must pass before the merge, like the other checks: no new bugs or vulnerabilities, and tests covering at least 80% of the lines you change.
3. Add labels before merging:
   - **What kind of change**, for the release notes: `enhancement`, `bug` or `documentation`.
   - **Which version**, if not the next patch: see the table below.
4. Squash-merge when the checks pass. The only merge method is squash; the branch is deleted.

## Versions and tags

Every merge to `main` gets a version tag automatically. The pull request's labels pick it:

| Label | Tag after `v0.1.4` |
|---|---|
| `major-release` | `v1.0.0` |
| `minor-release` | `v0.2.0` |
| `no-tag` | none; the change ships with the next tagged merge |
| none of these | `v0.1.5` |

Use at most one of them; a pull request with two cannot be merged. Use `no-tag` for changes not worth a version of their own, like workflow or doc changes. Versions only go up: the installer replaces only a lower version.

## Releasing

A tag is not a release. To release, on GitHub:

1. **Draft a new release** and pick a tag, usually the newest. Releasing a later tag includes every merge since the previous release.
2. Title it `DoableStack X.Y.Z`. Generate the notes, then write a short summary above them: *Highlights* (the main change for users, with any setup command), *Also in this release*, and an *Upgrading* line. [DoableStack 0.1.3](https://github.com/HQJaTu/DoableStack/releases/tag/v0.1.3) is the example.
3. Tick **Set as the latest release** and **Publish**.

A few minutes later the Release workflow has built the MSI from the tag, after running the tests, and attached `DoableStack-X.Y.Z.msi`. If that fails, fix the cause and run the *Release* workflow by hand with the tag.
