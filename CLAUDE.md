# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

FS.AutoServiceDiscovery.Extensions is a single NuGet library (`src/FS.AutoServiceDiscovery.Extensions`) that registers
services in `IServiceCollection` from attributes and conventions: `[ServiceRegistration]` (plain and generic
`<TService>` forms, keyed, TryAdd, several service types, order, profiles, `IgnoreInTests`), `[OpenGenericRegistration]`,
`[DecoratorService]`, `[ConditionalService]` (config key/value or an `IServiceCondition` type), a fluent builder
(`ConfigureAutoServices()`), naming conventions, plugins, an assembly scan cache, scope validation, a `DiscoveryReport`
and `VerifyAutoServices()` for users' tests. The package also ships a source generator + analyzer
(`src/FS.AutoServiceDiscovery.Extensions.Generators`, packed under `analyzers/dotnet/cs`) that emits a compile-time
manifest of each consuming assembly and reports ASD001–ASD006.

The package major version tracks the target framework: 11.x targets `net11.0` only (this branch line), 10.x targeted
`net10.0`. Do not add other target frameworks. The only package dependency is
`Microsoft.Extensions.Configuration.Binder`; DependencyInjection/Logging/Configuration `.Abstractions` come from the
.NET 11 shared framework — do not add them back as `PackageReference` (SDK reports NU1510, an error here because of
`TreatWarningsAsErrors`). **No new package dependencies in the library.** The generator may only use
build-time references with `PrivateAssets="all"`; check the nuspec after `dotnet pack`.

## Commands

SDK is pinned by `global.json` (11.0.100, `rollForward: latestFeature`), which also opts `dotnet test` into
Microsoft.Testing.Platform (required by xunit v3).

```bash
dotnet build -c Release                      # library, generator, tests, fixtures (0 warnings required)
dotnet test -c Release                       # all tests
dotnet test --project tests/FS.AutoServiceDiscovery.Extensions.Tests -- --filter-class "*ManifestParityTests"
dotnet test --project tests/FS.AutoServiceDiscovery.Extensions.Tests -- --filter-method "*Decorator*"

# coverage (line + branch; library and generator dlls only)
rm -rf TestResults && dotnet test -c Release -- --coverage --coverage-output-format cobertura \
  --coverage-output coverage.cobertura.xml --coverage-settings $PWD/tests/coverage.runsettings
f=$(find . -name coverage.cobertura.xml | head -1)
python3 tests/coverage_report.py $f --files                                            # per file, worst first
python3 tests/coverage_report.py $f --min-line 90 --min-branch 85 --diff-base main --min-diff-line 90   # CI gates

# packaging
dotnet pack src/FS.AutoServiceDiscovery.Extensions -c Release -o artifacts
```

CI (`.github/workflows/build.yml`) runs restore → build → test with coverage → coverage gates → vulnerable-package
check → pack. Gates (same as FS.Mediator): project line ≥ 90%, branch ≥ 85%, and on PRs ≥ 90% of changed coverable
lines. `release.yml` publishes to nuget.org with Trusted Publishing when a GitHub release `vX.Y.Z` matching
`<Version>` is published.

## Architecture

**One discovery pipeline (`Discovery/`).** Every public entry point — `AddAutoServices`, `ConfigureAutoServices…Apply()`,
`AddAutoServicesWithPerformanceOptimizations/WithCustomOptimizations`, `AddAutoServicesWithPlugin(s)`,
`OptimizedDiscoveryService` — builds a `DiscoveryRequest` and calls `DiscoveryEngine`. Never add a second pipeline;
the 10.x line had four that disagreed. Flow of `DiscoveryEngine.Register`: fluent `When(...)` gate → `Discover`
(`AssemblyScanner.Scan` → `TypeMetadata.For` → candidate filter: exclude, include, profile, `IgnoreInTests`,
conditions → `ServiceTypeResolver`: explicit types → naming conventions by priority → `I{Name}` → single
non-framework interface → self) → plugins (priority, then name) → `ServiceRegistrar.Register` (keyed, TryAdd,
`SharedInstance` for several service types on a Singleton/Scoped class) → `ServiceRegistrar.Decorate` (non-keyed
registration only) → `ScopeValidator` → `DiscoveryReport` callback. `DiscoveryRun` carries per-run state (clock,
instruments, report builder).

Behavior decisions to keep: attributes are read with `inherit: false`; non-public nested classes are registered;
"framework" interfaces are only `System`, `System.*` and `Microsoft.*` (a null namespace is a user interface);
`[ServiceRegistration]` on a generic type definition is skipped with a warning; a class whose explicit service type
it does not implement, or that carries both plain and generic forms of an attribute, is skipped and reported
(`skip.reason`). `EnablePerformanceOptimizations` only means "use the scan cache"; it never changes what is
registered.

**Caller assembly.** With no assemblies, public entry points use `Assembly.GetCallingAssembly()`. It only sees the
immediate caller, so it must be captured in the public method itself, marked
`[MethodImpl(MethodImplOptions.NoInlining)]`, and passed down — never in a private or chained method.

**Compile-time manifest (`SourceGeneration/` + generator project).** The generator emits `ServiceManifest.g.cs` with
a `[ModuleInitializer]` that registers an `IGeneratedServiceManifest` in `GeneratedManifestRegistry`; the scanner uses
it instead of `GetTypes()` + attribute reflection, falling back to reflection when absent (event 204 on failure).
Private/protected nested and file-local classes are listed by metadata name. Interfaces are still read with
`GetInterfaces()`. Anything the manifest carries must stay identical to the reflection path:
`SourceGeneration/ManifestParityTests` compares collections, reports, plugin input and logs for every scenario — add
new attribute data there. Opt-out: `<AutoServiceDiscoveryGenerateManifest>false</…>` (buildTransitive props). New
diagnostics go into `DiagnosticDescriptors.cs` and `AnalyzerReleases.Unshipped.md`. The library is **not** trim/AOT
safe; keep `[RequiresUnreferencedCode]` on entry points that can reflect.

**Caches and process-wide state.** `TypeMetadata` cache, `MemoryAssemblyScanCache` (`DiscoveryEngine.DefaultCache`)
and the naming-convention resolver cache are keyed by `Type`/`Assembly` with `ConditionalWeakTable` so collectible
load contexts can unload; never use `ConcurrentDictionary<Type,…>` or name-keyed caches for this. Cached objects are
immutable — never mutate a cached candidate.

**Time, logging, telemetry are injected/centralized.**
- Never call `DateTime.UtcNow/Now`, `Stopwatch`, `Task.Delay(TimeSpan)` or `CancelAfter` in library code. Discovery
  uses `AutoServiceOptions.TimeProvider`; DI-constructed classes take an optional trailing
  `TimeProvider? timeProvider = null` (and `IMeterFactory? meterFactory = null` where they emit metrics). New
  constructor parameters must be optional so existing registrations keep working.
- All log calls go through `Diagnostics/Log.cs` (`[LoggerMessage]`, event ids: 1xx discovery, 2xx assembly scan,
  3xx registration/decorators, 4xx plugins, 5xx scope validation, 6xx plugin coordinator/optimized service). Never
  reuse or renumber an id. `EnableLogging = false` silences everything. The logger comes from
  `AutoServiceOptions.LoggerFactory`, else an `ILoggerFactory` instance already in the collection, else `NullLogger`
  (no service provider exists at registration time — never call `BuildServiceProvider`).
- Telemetry: `ActivitySource`/`Meter` named `FS.AutoServiceDiscovery`, names prefixed `fs.auto_service_discovery.`,
  durations in seconds, bounded-cardinality tags. `AutoServiceDiscoveryTelemetry`'s XML docs are the spec: update them
  (and `docs/Telemetry.md`) with every span/tag/metric change. Skip reasons come from one vocabulary
  (`DiscoverySkipReason.ToTag()`), shared by telemetry and `DiscoveryReport`. Compute tag values only when a listener
  is enabled. `AutoServiceOptions.MeterFactory` isolates instruments per host/test.

**Options.** Every public settable option must be read by library code — implement an option or don't add it (11.0
removed several that never had an effect). Fluent methods write `AutoServiceOptions` through `BuildOptions()`; a new
`IFluentAutoServiceConfiguration` member is a breaking change for implementers and goes in the changelog.

## Tests (`tests/FS.AutoServiceDiscovery.Extensions.Tests`, xunit v3)

Rules from the maintainer:
- Tests must be as fast as possible and their duration must not vary between runs. **No real waiting**: no
  `Task.Delay`, `Thread.Sleep`, real-time CTS timeouts or wall-clock polling. Code that would wait must use a fake
  `TimeProvider` so the total time shrinks instead of really waiting.
- A flaky test is a bug: stop everything, analyze and fix the root cause; never re-run CI hoping it passes.
- Keep coverage above the CI gates; new or changed code should be fully covered (patch gate ≥ 90%). Every bug fix gets
  a regression test that fails without the fix.

Infrastructure and layout:
- Fixture assemblies `tests/*.Fixtures.*` (Basic, Generics, Decorators, Conditional, Scopes, GenericAttributes,
  Verification) hold the scanned types, so each scenario scans only what it needs. Keep fixture types in namespaces;
  deliberate misuses carry local `#pragma warning disable ASD00x`. Fixtures reference the generator as an analyzer, so
  they also carry manifests.
- `Infrastructure/Discovery.cs`: `[BothPaths]` runs a test on `DiscoveryPath.Standard` (generated manifest, no scan
  cache) and `DiscoveryPath.Optimized` (reflection scan through the process-wide scan cache);
  `Discover.Scan(path, assembly, configure)`, `Discover.ReflectionScan(...)` forces reflection
  (`UseGeneratedManifests = false`, per run, parallel-safe); `BuildStrict()` builds with scope and build validation.
- `TestClock.Create()` (a `FakeTimeProvider` at a fixed start) and `ClockAdvancingCache` make durations exact.
- `Telemetry/TelemetryCapture`: spans only from the test's own trace (a parent activity the test starts), metrics only
  from the test's own `IMeterFactory` — this is what keeps telemetry tests parallel-safe.
- `CapturingLoggerFactory` records log entries with event ids.
- Tests that read or reset process-wide caches use `[Collection(ProcessWideStateCollection.Name)]`
  (parallelization disabled). Everything else must be parallel-safe.
- `AssemblyWarmUp` (assembly fixture) warms discovery and Roslyn once, so JIT cost is not charged to the first test.
  If a new feature makes its first test noticeably slower, warm it there.
- Generator tests (`SourceGeneration/`) use `GeneratorHost` with shared references; assert incremental caching via
  tracking names.
- `xunit.runner.json` runs on half the cores for stable per-test durations.

## Conventions

- Commit messages: gitmoji + conventional type (`⬆️ chore: …`, `🐛 fix: …`, `✨ feat: …`, `✅ test: …`, `📝 docs: …`),
  body as bullets; add trailers (`Constraint:`, `Rejected:`, `Confidence:`, `Scope-risk:`, `Not-tested:`) when useful.
- Public API members need XML docs (`TreatWarningsAsErrors` is on).
- Record behavior or public API changes in `CHANGELOG.md` and `docs/` (the csproj `PackageReleaseNotes` is a short
  summary linking to the changelog); `docs/migration/upgrading.md` holds the version/framework table and breaking
  changes.
- Package validation is on (`EnablePackageValidation`, baseline = the last published version): `dotnet pack` fails
  with CP0001/CP0002 when public API breaks compatibility with it. Raise `PackageValidationBaselineVersion` after each
  release (and bump `<Version>` before the next one); reset it to the new x.0.0 when the major version changes.
