using Jibo.Cloud.Application.Abstractions;
using Jibo.Cloud.Domain.Models;

namespace Jibo.Cloud.Application.Services;

public static class RobotSpeechStylePreference
{
    public const string Default = "default";
    private const string PreferenceKey = "griffin-speech-style";

    public static string? Normalize(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Default => Default,
        "enthusiastic" => "enthusiastic",
        "sheepish" => "sheepish",
        _ => null
    };

    public static string Read(IPersonalMemoryStore memory, UserDeviceLink? owner) =>
        owner is null ? Default : Normalize(memory.GetPreference(Scope(owner), PreferenceKey)) ?? Default;

    public static void Save(IPersonalMemoryStore memory, UserDeviceLink owner, string style) =>
        memory.SetPreference(Scope(owner), PreferenceKey,
            Normalize(style) ?? throw new ArgumentException("Unsupported speech style.", nameof(style)));

    private static PersonalMemoryTenantScope Scope(UserDeviceLink owner) =>
        new(owner.UserId, $"robot-preferences:{owner.EffectiveOwnershipEpoch}", owner.DeviceId);
}
