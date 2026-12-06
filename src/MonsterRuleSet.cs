using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MonsterSounds;

internal sealed class MonsterRuleSet
{
    private readonly List<MonsterRule> _rules = new();

    public int Count => _rules.Count;

    public IEnumerable<MonsterRule> All => _rules;

    public static MonsterRuleSet LoadOrCreate(string path)
    {
        if (!File.Exists(path))
        {
            File.WriteAllText(path, Template);
            Plugin.Log.LogInfo($"Created example rules file at {path}");
        }

        var set = new MonsterRuleSet();
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#"))
                continue;

            var parts = line.Split('|');
            if (parts.Length < 2)
            {
                Plugin.Log.LogWarning($"Skipping malformed rule (need at least name|soundfile(s)): {raw}");
                continue;
            }

            var rule = new MonsterRule
            {
                NameMatch = parts[0].Trim(),
                SoundFiles = ParseSoundFiles(parts[1]),
            };

            if (rule.NameMatch.Length == 0 || rule.SoundFiles.Length == 0)
            {
                Plugin.Log.LogWarning($"Skipping rule with empty name or no sound files: {raw}");
                continue;
            }

            rule.Volume = ParseFloat(parts, 2, rule.Volume, 0f, 1f);
            rule.StepDistance = ParseFloat(parts, 3, rule.StepDistance, 0.1f, 20f);
            rule.MinWalkSpeed = ParseFloat(parts, 4, rule.MinWalkSpeed, 0f, 10f);
            rule.PitchVariation = ParseFloat(parts, 5, rule.PitchVariation, 0f, 0.9f);
            rule.MaxHearingDistance = ParseFloat(parts, 6, rule.MaxHearingDistance, 2f, 200f);

            set._rules.Add(rule);
        }

        return set;
    }

    // First matching rule wins, so put more specific names before broader ones.
    public MonsterRule? Match(string enemyName)
    {
        foreach (var rule in _rules)
        {
            if (enemyName.IndexOf(rule.NameMatch, StringComparison.OrdinalIgnoreCase) >= 0)
                return rule;
        }
        return null;
    }

    public IEnumerable<string> AllSoundFiles() =>
        _rules.SelectMany(r => r.SoundFiles).Distinct(StringComparer.OrdinalIgnoreCase);

    // The sound column is one file, or several separated by commas, and any
    // entry may use * / ? wildcards ("chef-*.mp3") which are expanded against
    // the sounds folder when the rules load. Duplicates are dropped so a
    // file listed twice doesn't get double odds.
    private static string[] ParseSoundFiles(string field)
    {
        var files = new List<string>();
        foreach (var entry in field.Split(','))
        {
            var name = entry.Trim();
            if (name.Length == 0)
                continue;

            if (name.IndexOfAny(new[] { '*', '?' }) < 0)
            {
                files.Add(name);
                continue;
            }

            var matches = Plugin.FindFiles(name);
            if (matches.Length == 0)
                Plugin.Log.LogWarning($"No sound files match '{name}' (looked in {Plugin.SoundsDir} and {Plugin.PluginDir})");
            files.AddRange(matches);
        }

        return files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static float ParseFloat(string[] parts, int index, float fallback, float min, float max)
    {
        if (parts.Length <= index)
            return fallback;

        if (!float.TryParse(parts[index].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            return fallback;

        return Math.Max(min, Math.Min(max, v));
    }

    // The default monsters.txt is embedded from sounds/monsters.txt at build
    // time (see the csproj), so the shipped file and the one recreated here
    // never drift apart.
    private static string Template
    {
        get
        {
            using var stream = typeof(MonsterRuleSet).Assembly.GetManifestResourceStream("monsters.txt")!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
