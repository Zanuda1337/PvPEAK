using System;
using System.IO;
using System.Globalization;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PvPEAK;

public class ConfigurationHandler
{
    private ConfigFile _config;
    public InputAction MenuAction { get; set; }

    public ConfigEntry<int> ConfigItemSafeDistance;
    public ConfigEntry<Key> KickKey;
    public ConfigEntry<bool> DisableKickAtCampfire;
    public ConfigEntry<Key> ScoreDisplayKey;
    public ConfigEntry<bool> FlyEnabled;
    public ConfigEntry<Key> FlyKey;
    public ConfigEntry<float> FlySpeed;
    public ConfigEntry<float> FastFlySpeed;
    public ConfigEntry<float> FirstFinishBase;
    public ConfigEntry<float> SupportMaximum;
    public ConfigEntry<float> DefaultParSeconds;
    public ConfigEntry<float> SimultaneousFinishSeconds;
    public ConfigEntry<string> LevelMultipliers;
    public ConfigEntry<string> LevelParSeconds;

    public int ItemSafeDistance => ConfigItemSafeDistance.Value;


    public ConfigurationHandler(ConfigFile configFile)
    {
        _config = configFile;
        
        Plugin.Logger.LogInfo("ConfigurationHandler initialising");

        ConfigItemSafeDistance = _config.Bind
        (
            "General",
            "Item Safe Distance",
            15,
            "The maximum distance you must be from a campfire to steal another team's items, in world units."
        );

        Plugin.Logger.LogInfo("ConfigurationHandler: Item Safe Distance Loaded: " + ConfigItemSafeDistance.Value);

        KickKey = _config.Bind("Controls", "Kick Key", Key.C,
            "Keyboard key used to kick in PvPEAK mode.");
        DisableKickAtCampfire = _config.Bind("Controls", "Disable Kick At Campfire", true,
            "Disable kicking within the configured item safe distance of a campfire.");
        ScoreDisplayKey = _config.Bind("Controls", "Score Display Key", Key.U,
            "Keyboard key used to show or hide the score display.");
        FlyEnabled = _config.Bind("Development", "Fly Enabled", false,
            "Allow development fly mode. Flight stays off until this is enabled.");
        FlyKey = _config.Bind("Development", "Fly Key", Key.G,
            "Keyboard key used to toggle development fly mode.");
        FlySpeed = _config.Bind("Development", "Fly Speed", 22f,
            "Flight speed in meters per second.");
        FastFlySpeed = _config.Bind("Development", "Fast Fly Speed", 66f,
            "Flight speed in meters per second while Shift is held.");

        FirstFinishBase = _config.Bind("Scoring", "First Finish Base", 100f,
            "Base points for the first finisher before level and speed multipliers.");
        SupportMaximum = _config.Bind("Scoring", "Support Maximum", 25f,
            "Maximum support points before the level multiplier.");
        DefaultParSeconds = _config.Bind("Scoring", "Default Par Seconds", 900f,
            "Default target time in seconds for the level speed bonus.");
        SimultaneousFinishSeconds = _config.Bind("Scoring", "Simultaneous Finish Seconds", 0.1f,
            "Maximum time difference for treating team finishes as simultaneous.");
        LevelMultipliers = _config.Bind("Scoring", "Level Multipliers", "1,1.5,2,2.5,3",
            "Comma-separated level multipliers; the final value is used for the final level.");
        LevelParSeconds = _config.Bind("Scoring", "Level Par Seconds", "900,900,900,900,900",
            "Comma-separated target times in seconds; missing entries use Default Par Seconds.");

        Plugin.Logger.LogInfo("ConfigurationHandler initialised");
    }

    internal float GetLevelValue(ConfigEntry<string> entry, int levelIndex, float fallback, bool last = false)
    {
        var values = entry.Value.Split(',');
        int index = last ? values.Length - 1 : levelIndex;
        if (index >= 0 && index < values.Length &&
            float.TryParse(values[index].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
            value > 0 && !float.IsInfinity(value) && !float.IsNaN(value))
            return value;
        Plugin.Logger.LogWarning($"Invalid or missing value in {entry.Definition.Key} for level {levelIndex + 1}; using {fallback}.");
        return fallback;
    }
}
