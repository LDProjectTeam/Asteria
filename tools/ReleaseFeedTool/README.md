# Asteria release feed tool

Creates the signed launcher-update assets consumed by `LauncherUpdateService`:

- `Asteria-Launcher-<version>.zip` — launcher files at the archive root, excluding `Bootstrapper/`
- `launcher-manifest.json` — signed `SignedManifestEnvelope` for the package
- `Asteria.Bootstrapper.exe` — the matching single-file bootstrapper asset

The private signing key must stay outside the repository. The current publisher key is
stored at `%USERPROFILE%\.vellum\keys\vellum-release-private.pem`; back it up and never
commit or upload it. Its public key is in `vellum-release-public.pem` and is trusted by
the launcher through `UpdateTrustedPublicKeys`.

## Key generation

```powershell
.\.dotnet\dotnet.exe run --project tools\ReleaseFeedTool\ReleaseFeedTool.csproj -c Release -- keygen `
  --private "$env:USERPROFILE\.vellum\keys\vellum-release-private.pem" `
  --public  "$env:USERPROFILE\.vellum\keys\vellum-release-public.pem" `
  --key-id  vellum-release-2026
```

Do not regenerate the key for a normal release: existing installations only trust the
public keys configured in their settings.

## Build the feed assets

Starting with 1.0.91 the default target is `asteria-vellum`. Keep using this
target in later releases so a Vellum user can skip 1.0.91. The Vellum release URL
redirects to the same GitHub asset as the Asteria URL. Keep that redirect and
the existing signing key in place.

The shared schema 1 payload lists both products in `compatibleAppIds`. It omits
the single-product `appId` because the shipped schema 1 clients default it to
their own product ID. New clients check the signed list. Use `--target asteria`
only for Asteria-only feeds. That mode writes the original single-product ID.

Publish both executables into a clean directory. Their file versions must match
the release. During a Vellum update the new bootstrapper keeps the filename
`Vellum.Bootstrapper.exe` so existing shortcuts keep working. The app installs
as `Asteria.exe` in the existing folder. Windows may still list the original
installer name.

```powershell
$version = '1.0.91'
$repo = 'LDProjectTeam/Asteria'
$tag = "v$version"
$publish = "artifacts\publish\$tag"
$out = "artifacts\github-feed\$tag"
$privateKey = "$env:USERPROFILE\.vellum\keys\vellum-release-private.pem"

.\.dotnet\dotnet.exe publish src\Asteria.App\Asteria.App.csproj -c Release -o $publish
.\.dotnet\dotnet.exe run --project tools\ReleaseFeedTool\ReleaseFeedTool.csproj -c Release -- build `
  --target asteria-vellum `
  --version $version `
  --publish-dir $publish `
  --output-dir $out `
  --private-key $privateKey `
  --key-id vellum-release-2026 `
  --package-url "https://github.com/$repo/releases/download/$tag/Asteria-Launcher-$version.zip" `
  --bootstrapper-url "https://github.com/$repo/releases/download/$tag/Asteria.Bootstrapper.exe"
```

Verify the envelope before uploading:

```powershell
.\.dotnet\dotnet.exe run --project tools\ReleaseFeedTool\ReleaseFeedTool.csproj -c Release -- verify `
  --manifest "$out\launcher-manifest.json" `
  --public-key "$env:USERPROFILE\.vellum\keys\vellum-release-public.pem"
```

## Publish

Upload these three files to the same GitHub release as the installers:

```powershell
gh release upload $tag `
  "$out\launcher-manifest.json" `
  "$out\Asteria-Launcher-$version.zip" `
  "$out\Asteria.Bootstrapper.exe" `
  --clobber
```

`LauncherUpdateManifestUrl` points at the stable latest-asset alias:

```text
https://github.com/LDProjectTeam/Asteria/releases/latest/download/launcher-manifest.json
```

The manifest itself references explicit tag URLs for its package and bootstrapper, so a
later `latest` release cannot make an older manifest point at the wrong package.
