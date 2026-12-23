using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Player settings (user://settings.cfg).</summary>
public sealed class Settings
{
    const string Path = "user://settings.cfg";
    public float Volume, SeaVolume, Mouse, Roll, Fov, Scale, Brightness, Bob;
    public int Quality; // 0 low, 1 medium, 2 high
    public bool Fullscreen, Vsync, ShowFps, InvertY, ShowGoals, Flashes, AutoScale, ThrowMark;

    /// <summary>Test runs use the original settings and never write the player's.</summary>
    public bool Frozen { get; init; }

    public Settings() => Reset();

    public void Reset()
    {
        (Volume, SeaVolume, Mouse, Roll, Fov, Scale, Brightness, Bob) = (0.8f, 0.8f, 1f, 0.35f, 75f, 1f, 1f, 0.7f);
        (Quality, Fullscreen, Vsync, ShowFps, InvertY, ShowGoals, Flashes, AutoScale, ThrowMark) = (1, true, true, false, false, true, true, true, true);
        Keys.Reset();
    }

    public static Settings Load()
    {
        var s = new Settings();
        var f = new ConfigFile();
        if (f.Load(Path) != Error.Ok) return s;
        float F(string k, float d, float min, float max) => Mathf.Clamp((float)f.GetValue("game", k, d), min, max);
        bool B(string k, bool d) => (bool)f.GetValue("game", k, d);
        s.Volume = F("volume", s.Volume, 0, 1);
        s.SeaVolume = F("sea_volume", s.SeaVolume, 0, 1);
        s.Mouse = F("mouse", s.Mouse, 0.2f, 3);
        s.Roll = F("roll", s.Roll, 0, 1);
        s.Fov = F("fov", s.Fov, 60, 100);
        s.Scale = F("scale", s.Scale, 0.5f, 1);
        s.Brightness = F("brightness", s.Brightness, 0.6f, 1.5f);
        s.Bob = F("bob", s.Bob, 0, 1);
        s.Quality = Mathf.Clamp((int)f.GetValue("game", "quality", s.Quality), 0, 2);
        (s.Fullscreen, s.Vsync, s.ShowFps, s.InvertY, s.ShowGoals, s.Flashes, s.AutoScale, s.ThrowMark) = (B("fullscreen", s.Fullscreen), B("vsync", s.Vsync), B("show_fps", s.ShowFps), B("invert_y", s.InvertY), B("show_goals", s.ShowGoals), B("flashes", s.Flashes), B("auto_scale", s.AutoScale), B("throw_mark", s.ThrowMark));
        Keys.Load(f);
        return s;
    }

    public void Save()
    {
        if (Frozen) return;
        var f = new ConfigFile();
        Keys.Save(f);
        foreach (var (k, v) in new (string, Variant)[]
        {
            ("volume", Volume), ("sea_volume", SeaVolume), ("mouse", Mouse), ("roll", Roll), ("fov", Fov), ("scale", Scale), ("brightness", Brightness), ("bob", Bob),
            ("quality", Quality), ("fullscreen", Fullscreen), ("vsync", Vsync), ("show_fps", ShowFps), ("invert_y", InvertY), ("show_goals", ShowGoals), ("flashes", Flashes), ("auto_scale", AutoScale), ("throw_mark", ThrowMark),
        }) f.SetValue("game", k, v);
        f.Save(Path);
    }
}

/// <summary>File side of the save. The previous save is kept as .bak, and an unreadable file is never overwritten.</summary>
public sealed class SaveStore(string path)
{
    readonly string _file = ProjectSettings.GlobalizePath(path);
    /// <summary>Set when a file could not be read and was put aside.</summary>
    public bool FoundBroken { get; private set; }

    public bool Write(World world)
    {
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_file)!);
            string tmp = _file + ".tmp";
            System.IO.File.WriteAllText(tmp, world.Save().ToJson());
            if (System.IO.File.Exists(_file)) System.IO.File.Replace(tmp, _file, _file + ".bak");
            else System.IO.File.Move(tmp, _file);
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("save failed: " + e.Message);
            return false;
        }
    }

    public World? Read()
    {
        foreach (var f in new[] { _file, _file + ".bak" })
        {
            if (!System.IO.File.Exists(f)) continue;
            try { return new World(SaveData.FromJson(System.IO.File.ReadAllText(f))); }
            catch (SaveException e)
            {
                GD.PushWarning($"{f}: {e.Message}");
                FoundBroken = true;
                System.IO.File.Move(f, $"{f}.illisible-{DateTime.Now:yyyyMMdd-HHmmss-fff}");
            }
        }
        return null;
    }

    // --- Copies: at each start, then every half hour ----------------------------------------------

    const int Kept = 12;
    string Shelf => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_file)!, "copies");
    string Mark => System.IO.Path.GetFileNameWithoutExtension(_file) + "-";

    /// <summary>An earlier state of the game, and when it was played.</summary>
    public sealed record Copy(string Path, DateTime When)
    {
        /// <summary>What to recognise it by. Null when it cannot be read.</summary>
        public (int Day, int Squares, int Things)? Summary()
        {
            try
            {
                var s = SaveData.FromJson(System.IO.File.ReadAllText(Path));
                return (1 + (int)((s.StartHour + s.Time / World.DayLengthSeconds * 24) / 24), s.Raft.Tiles.Count, s.Raft.Fixtures.Count);
            }
            catch (Exception e) when (e is SaveException or System.IO.IOException or UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>The latest first.</summary>
    public IReadOnlyList<Copy> Copies() => !System.IO.Directory.Exists(Shelf) ? [] :
        [.. System.IO.Directory.GetFiles(Shelf, Mark + "*.json").Select(f => new Copy(f, System.IO.File.GetLastWriteTime(f))).OrderByDescending(c => c.When)];

    /// <summary>Puts the file aside as it is now, unless the last copy says the same. Of those made here, named after their date, the oldest go.</summary>
    public void Keep()
    {
        try
        {
            if (!System.IO.File.Exists(_file)) return;
            System.IO.Directory.CreateDirectory(Shelf);
            var now = System.IO.File.ReadAllBytes(_file);
            if (Copies() is [var last, ..] && now.AsSpan().SequenceEqual(System.IO.File.ReadAllBytes(last.Path))) return;
            System.IO.File.Copy(_file, System.IO.Path.Combine(Shelf, $"{Mark}{System.IO.File.GetLastWriteTime(_file):yyyyMMdd-HHmmss-fff}.json"), true);
            foreach (var old in System.IO.Directory.GetFiles(Shelf, Mark + "????????-??????-???.json").OrderDescending().Skip(Kept)) System.IO.File.Delete(old);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { GD.PushWarning("copy failed: " + e.Message); }
    }

    /// <summary>The game goes back to that copy. What was being played is put aside first.</summary>
    public bool Return(Copy copy)
    {
        try
        {
            var wanted = System.IO.File.ReadAllBytes(copy.Path);
            Keep();
            System.IO.File.WriteAllBytes(_file + ".tmp", wanted);
            if (System.IO.File.Exists(_file)) System.IO.File.Replace(_file + ".tmp", _file, _file + ".bak"); else System.IO.File.Move(_file + ".tmp", _file);
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { GD.PushWarning("return failed: " + e.Message); return false; }
    }

    /// <summary>Starting over keeps the old game next to the new one, as .ancienne.</summary>
    public void Archive()
    {
        if (System.IO.File.Exists(_file)) System.IO.File.Move(_file, _file + ".ancienne", true);
        if (System.IO.File.Exists(_file + ".bak")) System.IO.File.Delete(_file + ".bak");
    }
}
