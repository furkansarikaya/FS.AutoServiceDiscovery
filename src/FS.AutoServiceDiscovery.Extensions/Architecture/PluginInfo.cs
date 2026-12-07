namespace FS.AutoServiceDiscovery.Extensions.Architecture;

/// <summary>
/// Contains information about a registered service discovery plugin for monitoring and debugging purposes.
/// 
/// This class serves as a "business card" for plugins - it provides essential information about
/// each plugin without exposing the plugin's internal implementation details. This information
/// is particularly valuable for system administrators and developers who need to understand
/// what plugins are registered and how they're configured.
/// </summary>
public class PluginInfo
{
    /// <summary>
    /// Gets or sets the unique name of the plugin.
    /// This name is used for identification, logging, and configuration purposes.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the execution priority of the plugin.
    /// Lower values indicate higher priority (executed first).
    /// </summary>
    public int Priority { get; set; }

    /// <summary>
    /// Gets or sets the full type name of the plugin implementation.
    /// This information is useful for debugging and understanding which specific
    /// implementation is being used.
    /// </summary>
    public string TypeName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the time (UTC) when this plugin was registered with the coordinator, read from the coordinator's
    /// <see cref="TimeProvider"/>.
    /// </summary>
    public DateTime RegistrationTime { get; set; }

    /// <summary>
    /// Gets or sets the time (UTC) when the coordinator last ran this plugin successfully, read from the coordinator's
    /// <see cref="TimeProvider"/>; <c>null</c> until then. A failed or invalid run does not update it.
    /// </summary>
    public DateTime? LastExecutionTime { get; set; }

    /// <summary>
    /// Gets or sets the version of the assembly that contains the plugin type: its informational version, else its
    /// assembly version; <c>null</c> when neither is available.
    /// </summary>
    public string? Version { get; set; }
}