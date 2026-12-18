using Astral.Core.WebProxy;

namespace Astral.Core.Targets;

public sealed class TargetRegistry
{
    // Signed publisher required before a per-user (LocalAppData) install is trusted.
    public const string UserInstallPublisherMetadataKey = "userInstallPublisher";

    private static readonly IReadOnlyList<string> BuiltInTargetOrder =
    [
        TargetIds.Discord,
        TargetIds.Azar,
        TargetIds.BigoLive,
        TargetIds.LiVU,
        TargetIds.RadioGarden,
        TargetIds.Pastebin,
        TargetIds.Wattpad,
        TargetIds.Roblox,
        TargetIds.Pixiv,
        TargetIds.FourChan
    ];

    private static readonly IReadOnlyDictionary<string, string> NeutralMetadata =
        new Dictionary<string, string>
        {
            ["note"] = "Bu preset yalnızca hedef kapsamını tanımlar. Erişim durumu zamanla değişebilir."
        };

    private readonly Dictionary<string, TargetDefinition> _targets;

    private TargetRegistry(IEnumerable<TargetDefinition> targets)
    {
        _targets = targets.ToDictionary(
            target => target.Id,
            StringComparer.OrdinalIgnoreCase);
    }

    public static TargetRegistry CreateDefault()
    {
        return new TargetRegistry(
        [
            Create(
                TargetIds.Discord,
                "Discord",
                TargetCategory.Communication,
                TargetScopeKind.ApplicationAndWeb,
                ["discord.com", "discordapp.com", "discordapp.net", "discord.gg", "discord.gift", "discord.media", "discordstatus.com", "discordcdn.com", "cdn.discordapp.com", "dl.discordapp.net", "updates.discord.com", "gateway.discord.gg", "media.discordapp.net"],
                ["Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe", "DiscordDevelopment.exe"],
                "discord",
                [
                    "discord.com",
                    "discord.gg",
                    "discordapp.com",
                    "discordapp.net",
                    "discordcdn.com",
                    "cdn.discordapp.com",
                    "dl.discordapp.net",
                    "gateway.discord.gg",
                    "media.discordapp.net",
                    "updates.discord.com"
                ],
                "https://discord.com/app"),
            Create(
                TargetIds.BigoLive,
                "Bigo Live",
                TargetCategory.LiveSocial,
                TargetScopeKind.Web,
                [
                    "bigo.tv",
                    "www.bigo.tv",
                    "mobile.bigo.tv",
                    "bigolive.tv",
                    "www.bigolive.tv"
                ],
                [],
                "bigo-live",
                [
                    "bigo.tv",
                    "www.bigo.tv"
                ],
                "https://www.bigo.tv"),
            Create(
                TargetIds.Azar,
                "Azar",
                TargetCategory.LiveSocial,
                TargetScopeKind.Web,
                [
                    "azarlive.com",
                    "www.azarlive.com",
                    "api.azarlive.com",
                    "azarlive.io",
                    "api.azarlive.io"
                ],
                [],
                "azar",
                [
                    "azarlive.com",
                    "www.azarlive.com"
                ],
                "https://azarlive.com"),
            Create(
                TargetIds.LiVU,
                "LiVU",
                TargetCategory.LiveSocial,
                TargetScopeKind.Web,
                [
                    "livuapp.com",
                    "www.livuapp.com",
                    "livu.me",
                    "www.livu.me",
                    "api.livu.me"
                ],
                [],
                "livu",
                [
                    "livuapp.com",
                    "www.livuapp.com",
                    "livu.me",
                    "www.livu.me"
                ],
                "https://livuapp.com"),
            Create(
                TargetIds.RadioGarden,
                "Radio Garden",
                TargetCategory.Media,
                TargetScopeKind.Web,
                [
                    "radio.garden",
                    "www.radio.garden"
                ],
                [],
                "radio-garden",
                [
                    "radio.garden",
                    "www.radio.garden"
                ],
                "https://radio.garden"),
            Create(
                TargetIds.Pastebin,
                "Pastebin",
                TargetCategory.Utility,
                TargetScopeKind.Web,
                [
                    "pastebin.com",
                    "www.pastebin.com",
                    "pastebin.pl",
                    "www.pastebin.pl"
                ],
                [],
                "pastebin",
                [
                    "pastebin.com",
                    "www.pastebin.com"
                ],
                "https://pastebin.com"),
            Create(
                TargetIds.Wattpad,
                "Wattpad",
                TargetCategory.ReadingWriting,
                TargetScopeKind.Web,
                ["wattpad.com", "www.wattpad.com", "api.wattpad.com", "img.wattpad.com", "static.wattpad.com"],
                [],
                "wattpad",
                ["wattpad.com", "www.wattpad.com"],
                "https://www.wattpad.com"),
            Create(
                TargetIds.Roblox,
                "Roblox",
                TargetCategory.Game,
                TargetScopeKind.ApplicationAndWeb,
                ["roblox.com", "www.roblox.com", "web.roblox.com", "apis.roblox.com", "auth.roblox.com", "assetdelivery.roblox.com", "setup.rbxcdn.com", "rbxcdn.com", "*.rbxcdn.com"],
                ["RobloxPlayerBeta.exe", "RobloxPlayerLauncher.exe", "RobloxStudioBeta.exe"],
                "roblox",
                ["roblox.com", "www.roblox.com"],
                "https://www.roblox.com",
                userInstallPublisher: "Roblox Corporation"),
            Create(
                TargetIds.Pixiv,
                "Pixiv",
                TargetCategory.Media,
                TargetScopeKind.Web,
                ["pixiv.net", "www.pixiv.net", "accounts.pixiv.net", "i.pximg.net", "s.pximg.net"],
                [],
                "pixiv",
                ["pixiv.net", "www.pixiv.net"],
                "https://www.pixiv.net"),
            Create(
                TargetIds.FourChan,
                "4chan",
                TargetCategory.Utility,
                TargetScopeKind.Web,
                ["4chan.org", "www.4chan.org", "boards.4chan.org", "sys.4chan.org", "4cdn.org", "i.4cdn.org", "s.4cdn.org"],
                [],
                "4chan",
                ["4chan.org", "boards.4chan.org"],
                "https://www.4chan.org")
        ]);
    }

    internal static TargetRegistry CreateDefaultWith(IEnumerable<TargetDefinition> additionalTargets)
    {
        var defaults = CreateDefault();
        return new TargetRegistry(defaults._targets.Values.Concat(additionalTargets));
    }

    public IReadOnlyList<TargetDefinition> GetBuiltInTargets()
    {
        return BuiltInTargetOrder
            .Where(_targets.ContainsKey)
            .Select(id => _targets[id])
            .ToArray();
    }

    public bool TryGet(string id, out TargetDefinition target)
    {
        return _targets.TryGetValue(id, out target!);
    }

    internal static TargetDefinition Create(
        string id,
        string label,
        TargetCategory category,
        TargetScopeKind scopeKind,
        IReadOnlyList<string> domains,
        IReadOnlyList<string> executableNames,
        string iconKey,
        IReadOnlyList<string>? probeHosts = null,
        string? launchUrl = null,
        string? userInstallPublisher = null)
    {
        var metadata = new Dictionary<string, string>(
            NeutralMetadata,
            StringComparer.OrdinalIgnoreCase);
        if (probeHosts is { Count: > 0 })
        {
            metadata["probeHosts"] = string.Join(";", probeHosts);
        }

        var targetLaunchUrl = string.IsNullOrWhiteSpace(launchUrl)
            ? "https://" + domains.First(domain => !domain.StartsWith("*.", StringComparison.Ordinal))
            : launchUrl.Trim();
        metadata["launchUrl"] = targetLaunchUrl;
        if (!string.IsNullOrWhiteSpace(userInstallPublisher))
        {
            metadata[UserInstallPublisherMetadataKey] = userInstallPublisher.Trim();
        }

        return new TargetDefinition(
            id,
            label,
            category,
            scopeKind,
            domains.Select(DomainPattern.Parse).ToArray(),
            executableNames.Select(name => new ExecutableHint(name)).ToArray(),
            iconKey,
            metadata);
    }
}
