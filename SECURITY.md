# Security Policy

## Supported Versions

Only the latest release of UncheckyNg is actively supported with security updates.

## Reporting a Vulnerability

Please report security vulnerabilities privately via GitHub Security Advisories on [mrtag-oss/unchecky-ng](https://github.com/mrtag-oss/unchecky-ng/security/advisories) or by opening a minimal issue requesting private contact without disclosing exploit details publicly.

## Architecture Security Guarantees

- **No DLL injection or global hooks**: UncheckyNg never injects code into other processes (`SetWindowsHookEx`, `CreateRemoteThread`, etc.).
- **Zero third-party NuGet dependencies**: Built solely on the standard .NET 10 Windows Desktop SDK.
- **Zero telemetry**: No outbound network traffic from the running application.
- **Verifiable builds**: Official release binaries are built directly from public source on GitHub Actions and published with SHA-256 checksums.
