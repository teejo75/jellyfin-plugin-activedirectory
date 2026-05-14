using System;
using System.Collections.Generic;
using System.Globalization;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.ActiveDirectory;

/// <summary>
/// Active Directory authentication plugin for Jellyfin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Application paths.</param>
    /// <param name="xmlSerializer">XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => "Active Directory Authentication";

    /// <inheritdoc />
    public override string Description =>
        "Authenticates Jellyfin users against an Active Directory domain via LDAP. " +
        "Supports just-in-time user provisioning with a configurable default policy " +
        "and an optional scheduled task that prunes Jellyfin users no longer present in AD.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("5a282226-ef88-4b53-b416-8e39d61a1ba6");

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.Configuration.configPage.html",
                    GetType().Namespace),
            }
        ];
    }
}
