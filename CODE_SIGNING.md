# Code signing policy

IslandDock is maintained by [Sakura083111](https://github.com/Sakura083111) and distributed through [GitHub Releases](https://github.com/Sakura083111/IslandDock/releases).

## Status

IslandDock releases through v0.3.4 are unsigned. In-app updates check the SHA-256 manifest from the official release or the GitHub API asset digest for download integrity. This does not authenticate the publisher independently of GitHub. We are seeking approval for the SignPath Foundation open source program. The intended arrangement, subject to acceptance, is **Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/)**. A release is signed only when the downloaded file has a valid Authenticode signature. SHA-256 checksums are published for file verification.

## Responsibilities and approval

- Committer and reviewer of external contributions — [Sakura083111](https://github.com/Sakura083111)
- Release and signing approver — [Sakura083111](https://github.com/Sakura083111)

Maintainers must use multi-factor authentication on GitHub and SignPath. External contributions require maintainer review, including changes to dependencies, build scripts and workflows. Each production signing request requires explicit approval after checking the source revision, workflow, version and artifact contents.

## Build and verification

[GitHub Actions](https://github.com/Sakura083111/IslandDock/actions/workflows/windows.yml) compiles the application and native library from source and builds the installer. Its artifacts are identified by commit SHA. Only reviewed builds from the official repository are eligible for signing. Third-party binaries are outside the scope of this project's signing requests. When signing is available, sign the application and library before packaging, then sign the installer and regenerate checksums from the final files.

See the [privacy policy](PRIVACY.md) for local settings, window and media information, and the optional Open-Meteo weather service.
