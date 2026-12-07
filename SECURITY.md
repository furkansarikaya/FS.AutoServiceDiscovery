# Security Policy

## Supported versions

| Version | Target framework | Security fixes |
|---|---|---|
| 11.x | `net11.0` | ✅ |
| 10.x and earlier | `net10.0` / older | ❌ — upgrade to 11.x |

Only the latest 11.x release receives fixes. Besides the .NET 11 shared framework, FS.AutoServiceDiscovery.Extensions
depends only on Microsoft.Extensions.* packages published by Microsoft; runtime and framework vulnerabilities are
fixed by updating .NET itself.

## Reporting a vulnerability

**Please do not open a public issue, discussion or pull request for a security problem.**

Report it privately through GitHub:
[Security → Report a vulnerability](https://github.com/furkansarikaya/FS.AutoServiceDiscovery/security/advisories/new).

Include what you can of:

- the affected version and .NET version,
- a description of the issue and its impact,
- steps or a minimal project that reproduces it,
- a suggested fix, if you have one.

## What to expect

- An acknowledgement within **5 working days**.
- An assessment (accepted / not a vulnerability / needs more information) within **14 days**.
- For accepted reports: a fix in a patch release, a GitHub security advisory, and credit in the advisory unless you
  prefer to stay anonymous.

Please give us a reasonable time to release a fix before disclosing the issue publicly.

## Scope

In scope: the `FS.AutoServiceDiscovery.Extensions` NuGet package and the code in this repository.

Out of scope: vulnerabilities in your own services, plugins, naming conventions or configuration, in .NET itself, or in third-party
packages your application uses alongside FS.AutoServiceDiscovery — report those to their maintainers.
