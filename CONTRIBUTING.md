# Contributing to FS.AutoServiceDiscovery

Thanks for helping! Bug reports, documentation fixes and pull requests are all welcome.

## Before you start

- **Bugs:** open an issue with the bug report template; a minimal reproduction (a class, the call, the
  `DiscoveryReport` text) makes a fix much faster.
- **Features:** open an issue first so we can agree on the design before you write code. FS.AutoServiceDiscovery has
  one package dependency (`Microsoft.Extensions.Configuration.Binder`) and we want to keep it that way.
- **Security problems:** do not open an issue, follow [SECURITY.md](SECURITY.md).

## Development setup

You need the .NET 11 SDK (the exact version is pinned in [`global.json`](global.json), which also opts `dotnet test`
into Microsoft.Testing.Platform as xunit v3 requires) and, for the coverage report, Python 3.

```bash
git clone https://github.com/furkansarikaya/FS.AutoServiceDiscovery.git
cd FS.AutoServiceDiscovery
dotnet build -c Release          # library, generator, tests, fixtures: 0 warnings required
dotnet test -c Release
```

Useful commands:

```bash
# one test class / test method (xunit v3 on Microsoft.Testing.Platform)
dotnet test --project tests/FS.AutoServiceDiscovery.Extensions.Tests -- --filter-class "*ManifestParityTests"
dotnet test --project tests/FS.AutoServiceDiscovery.Extensions.Tests -- --filter-method "*Decorator*"

# coverage with the same gates as CI
rm -rf TestResults && dotnet test -c Release -- --coverage --coverage-output-format cobertura \
  --coverage-output coverage.cobertura.xml --coverage-settings $PWD/tests/coverage.runsettings
python3 tests/coverage_report.py TestResults/coverage.cobertura.xml --files          # per file, worst first
python3 tests/coverage_report.py TestResults/coverage.cobertura.xml --min-line 90 --min-branch 85 \
  --diff-base main --min-diff-line 90

# package
dotnet pack src/FS.AutoServiceDiscovery.Extensions -c Release -o artifacts
```

`TreatWarningsAsErrors` is on: a warning fails the build.

## Branches and versions

- `main` holds the current major version (11.x, `net11.0` only).
- 10.x (`net10.0`) is not maintained any more.
- The package's major version follows the .NET version it targets. Please do not add other target frameworks.

Create your branch from `main` and open the pull request against `main`.

## Code guidelines

- **One discovery pipeline.** Every public entry point builds a `DiscoveryRequest` and calls the engine in
  `src/FS.AutoServiceDiscovery.Extensions/Discovery/`. Do not add a second pipeline: 10.x had four and they
  disagreed.
- **Time is injected.** In library code never call `DateTime.UtcNow`/`Now`, `Stopwatch`, `Task.Delay(TimeSpan)` or
  `CancelAfter`. Discovery uses `AutoServiceOptions.TimeProvider`; classes built by the container take an optional
  trailing `TimeProvider? timeProvider = null` (and `IMeterFactory? meterFactory = null` where they emit metrics).
- **Logging goes through `Diagnostics/Log.cs`.** Source-generated `[LoggerMessage]` methods with stable event ids:
  1xx discovery, 2xx assembly scan, 3xx registration and decorators, 4xx plugins, 5xx scope validation, 6xx plugin
  coordinator and `OptimizedDiscoveryService`. Never reuse or renumber an id. Do not call `BuildServiceProvider`
  during registration.
- **Telemetry names are documented on `AutoServiceDiscoveryTelemetry`.** Its XML docs are the specification: update
  them and [`docs/Telemetry.md`](docs/Telemetry.md) with every span, tag or metric change. Keep tag cardinality
  bounded, and report skip reasons through the one vocabulary (`DiscoverySkipReason.ToTag()`).
- **Type-keyed static caches use `ConditionalWeakTable`.** Never `ConcurrentDictionary<Type, ...>` or name-keyed
  caches, so collectible assembly load contexts can unload. Cached objects are immutable.
- **New constructor parameters are optional**, so existing registrations keep working. A new member on
  `IFluentAutoServiceConfiguration` breaks implementers: put it in the changelog.
- **Every public option must be read by library code.** Implement an option or do not add it.
- **The generator must stay in parity with reflection.** Anything the manifest carries must produce the same
  registrations, report, logs and plugin input as a reflection scan: add new attribute data to
  `SourceGeneration/ManifestParityTests`. New diagnostics go into `DiagnosticDescriptors.cs` and
  `AnalyzerReleases.Unshipped.md`.
- **Public API needs XML documentation** (the build generates the documentation file).
- **No new package dependencies** in `src/FS.AutoServiceDiscovery.Extensions`. The generator may only use build-time
  references with `PrivateAssets="all"`; check the nuspec after `dotnet pack`.
- The library is not trim or AOT safe by design; keep `[RequiresUnreferencedCode]` on entry points that reflect.

## Tests

Every change needs tests, and every bug fix needs a regression test that fails without the fix.

The test rules are strict because the suite has to stay fast and stable:

- **No real waiting.** No `Task.Delay`, `Thread.Sleep`, real-time timeouts or wall-clock polling. Code that would
  wait takes a fake `TimeProvider` (`TestClock.Create()`), so the total time shrinks instead of really waiting.
- **A test's duration must not vary between runs.**
- **A flaky test is a bug.** Find the root cause; do not re-run CI hoping it passes.
- **Parity tests for anything the manifest carries.** `[BothPaths]` runs a test on the generated-manifest path and on
  the reflection path (`Discover.Scan`, `Discover.ReflectionScan`).
- Tests that read or reset process-wide caches use `[Collection(ProcessWideStateCollection.Name)]`; everything else
  must be parallel-safe. Telemetry tests read only their own trace and their own `IMeterFactory`
  (`Telemetry/TelemetryCapture`).

Fixture assemblies `tests/*.Fixtures.*` hold the scanned types (Basic, Generics, Decorators, Conditional, Scopes,
GenericAttributes, Verification), so each scenario scans only what it needs; deliberate misuses carry a local
`#pragma warning disable ASD00x`. `tests/FS.AutoServiceDiscovery.Extensions.Tests/Infrastructure` has the helpers.

CI fails a pull request when project line coverage is below 90%, branch coverage below 85%, or less than 90% of the
changed lines are covered.

## Documentation

Every API, option, metric name, log event id and code sample in `README.md` and `docs/` must exist in the current
source. When behavior or public API changes, update the docs and add an entry to [CHANGELOG.md](CHANGELOG.md); breaking
changes also go into [docs/migration/upgrading.md](docs/migration/upgrading.md).

## Commits and pull requests

- Commit messages use a gitmoji and a conventional type: `🐛 fix: ...`, `✨ feat: ...`, `✅ test: ...`, `📝 docs: ...`,
  `⚡ perf: ...`, `♻️ refactor: ...`. Explain the *why* in a bullet body. Optional trailers (`Constraint:`, `Rejected:`,
  `Confidence:`, `Scope-risk:`, `Not-tested:`) record decisions worth keeping.
- Keep pull requests focused: one change per pull request is easier to review.

By contributing you agree that your contributions are licensed under the [MIT License](LICENSE).
