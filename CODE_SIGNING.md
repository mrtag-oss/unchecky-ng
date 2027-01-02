# Code Signing & Build Provenance Policy

## Current Signing Status

Official UncheckyNG release binaries are currently distributed **unsigned** (without an Authenticode code signing certificate). Every release includes a `SHA256SUMS.txt` checksum file and is built from the public MIT-licensed source code in `https://github.com/mrtag-oss/unchecky-ng`.

When UncheckyNG qualifies for free OSS code signing (such as SignPath Foundation) or obtains an open-source Authenticode certificate, official releases will be signed directly from GitHub Actions using the existing signing workflow in `.github/workflows/release.yml`.

## Privacy Policy

UncheckyNG does not collect, store remotely, or transfer any personal data, telemetry, or system information. Optional network connections are strictly limited to:

1. **GitHub Releases update checks** — reading `https://api.github.com/repos/mrtag-oss/unchecky-ng/releases/latest` (configurable in Settings via "Automatically check for updates on startup" or triggered manually via "Check for updates") and, only when explicitly approved by the user, downloading `UncheckyNG_Setup.msi` (or legacy `.exe`) and `SHA256SUMS.txt` from official GitHub Releases to verify the SHA-256 checksum locally before launching the installer. No user identifiers, machine IDs, cookies, or telemetry headers are sent.
2. **`.NET 10 Desktop Runtime` setup** — downloading the official Microsoft `.NET 10 Desktop Runtime (x64)` during installation if it is not already installed on the machine.

All activity logs, rules, and settings remain strictly local in `%LocalAppData%\UncheckyNG`.

## Build Provenance & Signing Process

- All official release binaries (`UncheckyNG.exe`, `UncheckyNG.dll`, `UncheckyNG.Core.dll`, and the WiX Toolset v5 Windows Installer package `UncheckyNG_Setup.msi`) are built from source code in `https://github.com/mrtag-oss/unchecky-ng` via `.github/workflows/release.yml` on GitHub-hosted `windows-latest` runners.
- Once Authenticode signing is configured, unsigned build artifacts will be submitted directly from the GitHub Actions job for signing with manual approval by a designated project Approver before publication to GitHub Releases.

## Project Team Roles

- **Committers**: [@mrtag-oss](https://github.com/mrtag-oss)
- **Reviewers**: [@mrtag-oss](https://github.com/mrtag-oss)
- **Approvers**: [@mrtag-oss](https://github.com/mrtag-oss)

## Reporting Security Issues

If you discover a security vulnerability or suspect a tampered or improperly built binary, please follow the reporting instructions in [SECURITY.md](SECURITY.md).
