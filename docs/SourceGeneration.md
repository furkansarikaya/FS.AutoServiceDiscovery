# Source Generation and Analyzers

The package ships a Roslyn incremental source generator and analyzer
(`analyzers/dotnet/cs/FS.AutoServiceDiscovery.Extensions.Generators.dll`, `netstandard2.0`). They run at build time
only: the generator is not a package dependency (the package still lists only
`Microsoft.Extensions.Configuration.Binder`) and nothing is added to your application's run-time references.

You do not write any code for it. Adding the package to a project is enough.

## The discovery manifest

In every project that references the package, the generator writes `ServiceManifest.g.cs`: a list of every
non-abstract class carrying `[ServiceRegistration]`, `[OpenGenericRegistration]` or `[DecoratorService]` (plain or
generic form, derived attribute classes included), with its discovery and `[ConditionalService]` attributes
constructed in generated code exactly as the runtime would construct them from metadata. A `[ModuleInitializer]`
registers it with `GeneratedManifestRegistry` when the assembly loads.

When discovery scans an assembly that has a manifest it reads the candidates from the manifest: no
`Assembly.GetTypes()`, no attribute reflection per type, no scan cache lookup. Everything after the scan is the
same code as for a reflection scan: profiles, `IgnoreInTests`, include and exclude filters, conditions, `When(...)`,
naming conventions, plugins, TryAdd, decorators, scope validation, the report and telemetry. Candidates are ordered by
metadata token (the `GetTypes()` order), so registrations come out in the **same order** as a reflection scan.

To see the generated file: `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>` writes it under
`obj/.../generated/`.

### Classes the manifest cannot name

Classes that generated code cannot name (private or protected nested classes, file-local classes,
`[Obsolete(error: true)]` or `[Experimental]` types) or whose attribute arguments name such types are listed by their
metadata name (`Type.GetType("N.Outer+Inner")`, resolved within the assembly). Discovery reads the attributes of
those classes by reflection, for those classes only. They are still registered.

### Implemented interfaces

Interfaces are still read from the run-time type (`Type.GetInterfaces()`, only for candidate classes): their order is
what naming conventions see, and the interfaces of a generic class (`IRepository<T>`) cannot be written as `typeof`.

### Fallbacks

- **No manifest** (generator turned off, an older build of the assembly, a dynamic assembly, an `Assembly` subclass):
  the assembly is scanned by reflection, with the scan cache, as before.
- **Module initializer not run yet** (an assembly reached only through `typeof(X).Assembly`): discovery runs the
  assembly's module constructor, so the manifest is used.
- **Manifest unreadable** (for example a type cannot be loaded): discovery logs a warning (event 204) and scans that
  assembly by reflection.

### Cache and report

Assemblies read from a manifest bypass the scan cache: neither `CustomCache` nor the default cache is queried or
filled, `CacheStatistics` do not count them and `EnablePerformanceOptimizations` makes no difference for them. They
show up as `ScanCacheResult.Generated` in the [report](DiscoveryReport.md), `fs.auto_service_discovery.cache.result =
generated` in [telemetry](Telemetry.md) and as log event 203 (Debug).

### Turning it off

Per project, in the project that references the package:

```xml
<PropertyGroup>
  <AutoServiceDiscoveryGenerateManifest>false</AutoServiceDiscoveryGenerateManifest>
</PropertyGroup>
```

(made visible to the generator by the package's `buildTransitive/FS.AutoServiceDiscovery.Extensions.props`.) Discovery
then scans that assembly by reflection. The analyzer is independent of this property.

### Public infrastructure for generated code

Namespace `FS.AutoServiceDiscovery.Extensions.SourceGeneration`, all `[EditorBrowsable(Never)]`:
`GeneratedManifestRegistry.Register(Assembly, IGeneratedServiceManifest)`, `IGeneratedServiceManifest`,
`GeneratedServiceType(Type, Attribute[]?)` (null attributes means "read by reflection") and the assembly marker
`GeneratedServiceManifestAttribute`. They exist for the generated code; do not call them.

## What it buys, and what it does not

**Startup.** The scan cost is proportional to the attributed classes instead of every type of every scanned assembly.
A rough measurement (first discovery of one assembly with 5,000 plain classes and 100 attributed ones, cold process,
three runs): about 16 ms with the manifest against about 23.5 ms with the reflection scan; the rest is JIT of the
pipeline and the container descriptors. The gain grows with the number of types and shrinks with the number of
attributed classes. Measure your own application with the `discover` span or `DiscoveryReport.Duration`.

**Compile-time diagnostics.** Mistakes that used to surface as warning logs at startup are reported while you build
(next section).

**It is not trim or AOT safe.** Every entry point keeps `[RequiresUnreferencedCode]` and the package keeps
`IsAotCompatible=false`. Still reflection-based with a manifest:

- `Type.GetInterfaces()` on candidate classes;
- type-based `ServiceDescriptor`s: the container chooses constructors by reflection, and the manifest's `typeof` keeps
  the classes but not their constructors;
- decorators (`ActivatorUtilities`);
- `[ConditionalService(typeof(X))]` (`Activator.CreateInstance`; `[ConditionalService<X>]` uses `new X()`);
- scope validation and `VerifyAutoServices` (constructor reflection);
- naming conventions, filters and plugins (your code over `Type`);
- the reflection fallback for assemblies without a manifest and for classes listed by name.

A trim-safe entry point would need generated registrations and factories for every class and decorator and a
reflection-free scope validator; it is not part of 11.0.

## Analyzer diagnostics

All rules are warnings in category `Usage`, enabled by default, and each is the build-time twin of something discovery
does at run time (a skip, with a log event and a skip reason). The analyzer checks the same attribute forms and uses
the same precedence as the engine. It reports on the class declaration.

| Id | Reports | Run-time counterpart |
|---|---|---|
| ASD001 | `[DecoratorService]` / `[DecoratorService<T>]` class does not implement the decorated type (open generic decorated types included) | skip `invalid_decorator`, event 103 |
| ASD002 | explicit `ServiceType`, a `ServiceTypes` entry or the `TService` of `[ServiceRegistration<TService>]` is not implemented | skip `invalid_service_type`, event 107 |
| ASD003 | plain and generic form of `[ServiceRegistration]` (or of `[DecoratorService]`) on one class | skip `ambiguous_attribute`, event 106 |
| ASD004 | `[ServiceRegistration]` on a generic type definition (or on a class nested in a generic class) | skip `generic_definition`, event 105 |
| ASD005 | `[ConditionalService(typeof(X))]` where X is not a non-abstract, non-generic class implementing `IServiceCondition`, or has no public parameterless constructor | the condition throws (event 102), the class is not registered |
| ASD006 | a discovery attribute on an abstract or static class | never a candidate |

### ASD001 Decorator does not implement its decorated service type

```csharp
[DecoratorService<IMessageSender>]
public class NotADecorator(IGreeter inner)         // ASD001: does not implement IMessageSender
{
    public IGreeter Inner => inner;
}

[DecoratorService<IMessageSender>]
public class FixedDecorator(IMessageSender inner) : IMessageSender      // fix: implement the type
{
    public string Send(string message) => inner.Send(message);
}
```

Fix: implement the decorated type, or decorate a type the class does implement. An open generic service type
(`typeof(IRepository<>)`) cannot be decorated.

### ASD002 Class does not implement its explicit service type

```csharp
[ServiceRegistration(ServiceLifetime.Scoped, ServiceType = typeof(IExportSink))]    // ASD002
public class AuditOnly : IAuditSink;

[ServiceRegistration(ServiceLifetime.Scoped, ServiceType = typeof(IExportSink))]    // fix: implement it, or name a type the class implements
public class AuditAndExport : IAuditSink, IExportSink;
```

### ASD003 More than one form of a discovery attribute

```csharp
[ServiceRegistration(ServiceLifetime.Scoped)]
[ServiceRegistration<IGreeter>(ServiceLifetime.Scoped)]             // ASD003: the compiler accepts both
public class BothForms : IGreeter
{
    public string Greet(string name) => name;
}
```

Fix: keep one attribute; list extra service types in `ServiceTypes`.

### ASD004 `[ServiceRegistration]` on a generic type definition

```csharp
[ServiceRegistration(ServiceLifetime.Scoped)]                        // ASD004
public class GenericService<T> : IRepository<T>;

[OpenGenericRegistration(ServiceLifetime.Scoped)]                    // fix
public class FixedRepository<T> : IRepository<T>;
```

### ASD005 Unusable condition type

```csharp
public class NotACondition;

[ServiceRegistration(ServiceLifetime.Scoped)]
[ConditionalService(typeof(NotACondition))]                           // ASD005: not an IServiceCondition
public class NeverRegistered : IGreeter
{
    public string Greet(string name) => name;
}
```

Fix: implement `IServiceCondition` with a public parameterless constructor, or use `[ConditionalService<TCondition>]`
whose requirements the compiler checks.

### ASD006 Discovery attribute on a class that is never registered

```csharp
[ServiceRegistration(ServiceLifetime.Scoped)]                         // ASD006: abstract
public abstract class AbstractBase : IGreeter
{
    public abstract string Greet(string name);
}

[ServiceRegistration(ServiceLifetime.Scoped)]                         // fix: attributes are not inherited, put it on each concrete class
public class ConcreteGreeter : AbstractBase
{
    public override string Greet(string name) => name;
}
```

### Severity and suppression

Escalate or silence a rule like any analyzer rule:

```ini
# .editorconfig
dotnet_diagnostic.ASD002.severity = error
dotnet_diagnostic.ASD006.severity = none
```

```xml
<NoWarn>$(NoWarn);ASD004</NoWarn>
<!-- or keep the warning but don't fail TreatWarningsAsErrors builds on it -->
<WarningsNotAsErrors>$(WarningsNotAsErrors);ASD006</WarningsNotAsErrors>
```

```csharp
#pragma warning disable ASD005 // the test deliberately uses an invalid condition type
```

Projects with `TreatWarningsAsErrors` see these warnings as errors exactly where discovery would already skip the
class at run time: fix the attribute or suppress the rule.
