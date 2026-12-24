# Code Signing Policy

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## Privacy Policy

UncheckyNg does not collect, store remotely, or transfer any personal data, telemetry, or system information to any networked systems unless explicitly initiated by the user or administrator operating it (for example, downloading the official Microsoft .NET 10 Desktop Runtime during installation when it is not already installed on the machine). All activity logs, rules, and settings remain strictly local in `%LocalAppData%\UncheckyNg`.

## Build Provenance & Signing Process

- All signed release binaries (`UncheckyNg.exe`, `UncheckyNg.dll`, `UncheckyNg.Core.dll`, and the Inno Setup installer `UncheckyNg_Setup.exe`) are built exclusively from source code in `https://github.com/mrtag-oss/unchecky-ng` on GitHub-hosted `windows-latest` runners via GitHub Actions.
- Unsigned build artifacts are uploaded directly from the GitHub Actions job and submitted to SignPath via `signpath/github-action-submit-signing-request`.
- Release signing requires manual approval by a designated project Approver in the SignPath console before the signed release is published to GitHub Releases.

## Project Team Roles

- **Committers**: [@mrtag-oss](https://github.com/mrtag-oss)
- **Reviewers**: [@mrtag-oss](https://github.com/mrtag-oss)
- **Approvers**: [@mrtag-oss](https://github.com/mrtag-oss)

## Reporting Security Issues

If you discover a security vulnerability or suspect an improperly signed binary, please follow the reporting instructions in [SECURITY.md](SECURITY.md).
