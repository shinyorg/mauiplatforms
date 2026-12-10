# Impeller package smoke test

Tiny iOS, Android, macOS and web apps that use Platform.Maui.Impeller **only through its NuGet packages**, never through
project references, so a broken package (a native file at the wrong path, a missing build file) fails here before it
ships. They're isolated from the repository's build files (their own Directory.Build.* and NuGet.config).

```bash
# after packing (dotnet build impeller-release.slnf -c Release -p:ImpellerReleaseVersion=X), from the repo root:
tests/Impeller.PackageSmoke/build.sh X
```

The impeller-release job runs it before publishing.
