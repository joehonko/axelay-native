using Axelay.Assets.Pack;
using Axelay.Core.Objects;
using Axelay.Core.Player;
using Axelay.Core.Stage;

namespace Axelay.Core.Tests.Replay;

/// <summary>
/// One logic step of a tools/mesen/log-ship.lua capture ("l" row, with that step's "o" and "b" rows): work-RAM values as the
/// step left them. <see cref="Word"/> reads any logged address by its work-RAM address.
/// </summary>
public sealed class ShipStep
{
    private static readonly int[] Singles =
        [0x32, 0x34, 0x36, 0x38, 0xD6, 0xF0, 0xF4, 0x0E70, 0x0E72, 0x0E7C, 0x4E, 0x5E, 0x60, 0xD2, 0x081E, 0x1014, 0x0358, 0x0376,
         0x1E20, 0x1E24, 0x0602];
    private static readonly (int From, int Length)[] Blocks = [(0x1000, 24), (0x0322, 10), (0x0330, 10), (0x0362, 8), (0x58, 4)];
    // after the blocks (M3 step 5a): the random state and the object offsets
    private static readonly int[] Extras = [0x56, 0x0600, 0x84, 0x86, 0x74, 0x76, 0x7A, 0x7C, 0x80, 0xB8, 0x1E22, 0x0370];

    // "e" row (tools/mesen/log-stage.lua, M4): two blocks, then words, then the effect list
    private static readonly (int From, int Length)[] StageBlocks = [(0x0300, 8), (0x1E4C, 4)];
    private static readonly int[] StageWords =
        [0x0374, 0x0376, 0x0378, 0x62, 0x70, 0x72, 0x6C, 0x0326, 0x0328, 0x5E, 0xD2, 0x0600, 0x1E22, 0x1E26, 0x080C];

    // every logged address gets a fixed index into each step's byte array (19,000 steps of the stage capture stay small)
    private static readonly Dictionary<int, int> Index = BuildIndex();
    private static Dictionary<int, int> BuildIndex()
    {
        var index = new Dictionary<int, int>();
        void Add(int a) => index.TryAdd(a, index.Count);
        foreach (int a in Singles.Concat(Extras).Concat(StageWords)) { Add(a); Add(a + 1); }
        foreach (var (from, length) in Blocks.Concat(StageBlocks)) for (int i = 0; i < length; i++) Add(from + i);
        return index;
    }

    private readonly byte[] _bytes = new byte[Index.Count];
    private readonly bool[] _logged = new bool[Index.Count];

    private void Set(int address, byte value)
    {
        int i = Index[address];
        _bytes[i] = value;
        _logged[i] = true;
    }

    private void SetWord(int address, int value)
    {
        Set(address, (byte)value);
        Set(address + 1, (byte)(value >> 8));
    }

    public int Frame { get; }

    /// <summary>"e" row: the effect list $0D00-$0DFF after the step; empty for log-ship captures.</summary>
    public byte[] Effects { get; private set; } = [];

    /// <summary>"c" row: palette-buffer entries ($7E:2200 + 2 x index) that changed in this step, as (index, BGR555).</summary>
    public IReadOnlyList<(int Index, ushort Colour)> PaletteChanges { get; internal set; } = [];

    /// <summary>Whether the step has its "e" row (log-stage captures).</summary>
    public bool HasStageRow { get; private set; }

    /// <summary>Reads an "e" row into the step.</summary>
    internal void AddStageRow(string[] f)
    {
        int c = 2;
        foreach (var (from, length) in StageBlocks)
        {
            var bytes = Convert.FromHexString(f[c++]);
            for (int i = 0; i < length; i++) Set(from + i, bytes[i]);
        }
        foreach (int a in StageWords) SetWord(a, Convert.ToInt32(f[c++], 16));
        Effects = Convert.FromHexString(f[c]);
        HasStageRow = true;
    }

    /// <summary>Live object records after the ship's (index 1-88 = record $1000 + 24 x index), 24 bytes each.</summary>
    public IReadOnlyDictionary<int, byte[]> Objects { get; internal set; } = new Dictionary<int, byte[]>();

    /// <summary>Sprite buffer $1A00-$1A3F (16 sprites, 4 bytes each) and $1D80-$1D83.</summary>
    public byte[] Sprites { get; internal set; } = [];

    /// <summary>$BA as the step left it (the "a" row, M6 step 9 captures on; null before): bit 3 is the phase of the every-other-step checks.</summary>
    public ushort? Alternate { get; internal set; }

    /// <summary>"k" row (M3 step 5a): the random state when the ship's code started ($00:BB1A, after the enemies) and when the
    /// player-object loop started ($02:98E9), and the 28 player records' hit bytes as the loop found them. Null when the
    /// step did not reach the loop (fly-in, pause).</summary>
    public (ushort RngAtShip, ushort RngAtObjects, byte[] Hits, int EnemyPointer, uint EnemyFree)? Hook { get; internal set; }

    public ShipStep(string[] f)
    {
        Frame = int.Parse(f[1]);
        for (int i = 0; i < Singles.Length; i++) SetWord(Singles[i], Convert.ToInt32(f[2 + i], 16));
        for (int b = 0; b < Blocks.Length; b++)
        {
            var bytes = Convert.FromHexString(f[2 + Singles.Length + b]);
            for (int i = 0; i < Blocks[b].Length; i++) Set(Blocks[b].From + i, bytes[i]);
        }
        int e0 = 2 + Singles.Length + Blocks.Length;
        for (int i = 0; i < Extras.Length && e0 + i < f.Length; i++) SetWord(Extras[i], Convert.ToInt32(f[e0 + i], 16));
    }

    public byte Byte(int address) =>
        Index.TryGetValue(address, out int i) && _logged[i] ? _bytes[i] : throw new KeyNotFoundException($"${address:X4} not logged");
    public ushort Word(int address) => (ushort)(Byte(address) | Byte(address + 1) << 8);
}

/// <summary>End-of-frame row ("f"): the step counter and the layers' horizontal scroll registers after that frame.</summary>
public sealed record ShipFrame(int Frame, ushort Counter, int Bg1HScroll, int Bg2HScroll, int Bg3HScroll);

/// <summary>A write to a watched address ("w" row): frame, address, value, PC (one byte past the writing instruction).</summary>
public sealed record ShipWrite(int Frame, int Address, int Value, int Pc);

/// <summary>A log-ship capture: settings, steps in order, frames, watched writes.</summary>
public sealed record ShipCapture(IReadOnlyList<int> Settings, IReadOnlyList<ShipStep> Steps, IReadOnlyDictionary<int, ShipFrame> Frames,
    IReadOnlyList<ShipWrite> Writes)
{
    public const string EnvironmentVariable = "AXELAY_CAPTURE_SHIP";

    /// <summary>The repository's assets/base, or a skip when there is no pack (the public tree has none: it is built from the ROM).</summary>
    public static string BasePackRoot()
    {
        var path = Path.Combine(RepoRoot(), "assets", "base");
        Skip.IfNot(File.Exists(Path.Combine(path, "manifest.json")), "base pack not found: assets/base");
        return path;
    }

    public static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axelay.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    /// <summary>The file named by <see cref="EnvironmentVariable"/>, else the newest captures/ship-*/ship-*.csv; null if none (tests skip).</summary>
    public static string? FindFile()
    {
        var path = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(path)) return File.Exists(path) ? path : null;
        var captures = Path.Combine(RepoRoot(), "captures");
        if (!Directory.Exists(captures)) return null;
        return Directory.GetDirectories(captures, "ship-*").SelectMany(d => Directory.GetFiles(d, "ship-*.csv"))
            .OrderByDescending(Path.GetFileName).FirstOrDefault();
    }

    public const string StageEnvironmentVariable = "AXELAY_CAPTURE_STAGE";

    /// <summary>The segment files of a tools/mesen/log-stage.lua capture in order (stage-0.csv, stage-1.csv, ...): from the folder
    /// named by <see cref="StageEnvironmentVariable"/>, else the newest captures/stage-* folder; null if none (tests skip).</summary>
    public static IReadOnlyList<string>? FindStageFiles()
    {
        var folder = Environment.GetEnvironmentVariable(StageEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(folder))
        {
            var captures = Path.Combine(RepoRoot(), "captures");
            if (!Directory.Exists(captures)) return null;
            folder = Directory.GetDirectories(captures, "stage-*").Where(d => File.Exists(Path.Combine(d, "stage-0.csv")))
                .OrderByDescending(Path.GetFileName).FirstOrDefault();
            if (folder == null) return null;
        }
        var files = new List<string>();
        for (int n = 0; File.Exists(Path.Combine(folder, $"stage-{n}.csv")); n++) files.Add(Path.Combine(folder, $"stage-{n}.csv"));
        return files.Count > 0 ? files : null;
    }

    private static ShipCapture? _stage1;

    /// <summary>Stage 1 of the newest log-stage capture (its steps through the stage clear: the first step whose row shows a
    /// mode other than 5 and 6 is the last), loaded once per test run; null if there is none.</summary>
    public static ShipCapture? Stage1()
    {
        if (_stage1 != null) return _stage1;
        var files = FindStageFiles();
        if (files == null) return null;
        var all = Load(files);
        // through the stage-clear step: its row already shows mode $0B ($00:A33E switches the mode inside the step, M4 step 11)
        int end = all.Steps.ToList().FindIndex(s => s.Word(0x32) is not (5 or 6)) + 1;
        if (end <= 0) end = all.Steps.Count;
        int lastFrame = end < all.Steps.Count ? all.Steps[end].Frame : int.MaxValue;
        return _stage1 = all with { Steps = all.Steps.Take(end).ToList(), Writes = all.Writes.Where(w => w.Frame < lastFrame).ToList() };
    }

    private static ShipCapture? _stage2;

    /// <summary>Stage 2 of the newest captures/stage2-* folder (M5: log-stage.lua segments 6-15, continued from the stage
    /// capture's state at frame 17,500; docs/stage2-findings.md section 0): from its setup (the first step in mode 5) through
    /// the stage-clear step (mode $0B, frame 41,906), loaded once per test run; null if there is none (tests skip).</summary>
    public static ShipCapture? Stage2()
    {
        return _stage2 ??= LoadStage2(Stage2Folder(), toTheEnd: false);
    }

    private static ShipCapture? _beam;

    /// <summary>Stage 2's boss firing the cannon's beam (M5 step 10, docs/stage2-findings.md section 18): the newest
    /// captures/boss2beam-* folder, segments 6-11 of the stage 2 capture with segments 12-15 made again from its state at 32,500
    /// with the ship kept high during the boss (log-stage.lua AXELAY_BOSS_Y=30), from the setup to the capture's last step (the
    /// boss still alive); null if there is none.</summary>
    public static ShipCapture? Stage2Beam() => _beam ??= LoadStage2(BeamFolder(), toTheEnd: true);

    public static string? BeamFolder() => Newest("boss2beam-*");

    private static ShipCapture? LoadStage2(string? folder, bool toTheEnd) =>
        LoadStage(folder, 6, int.MaxValue, toTheEnd) is { } capture ? capture with { SideView = true } : null;

    private static ShipCapture? _stage3;

    /// <summary>Stage 3 of the newest captures/stage3-* folder (M5 step 12a: log-stage.lua segments 16-23, continued from the stage
    /// 2 capture's state at frame 42,500; docs/stage3-findings.md section 0): from its setup (the first step in mode 5, frame 42,733)
    /// through the stage-clear step (mode $0B, frame 60,524), loaded once per test run; null if there is none (tests skip). A top
    /// view like stage 1; segments 24-27 hold stage 4 and are not read.</summary>
    public static ShipCapture? Stage3() => _stage3 ??= LoadStage(Stage3Folder(), 16, 23, toTheEnd: false) is { } c ? c with { TopViewSetup = true } : null;

    /// <summary>The newest captures/stage3-* folder with a stage-16.csv (its video-memory dumps and screenshots sit beside), or null.</summary>
    public static string? Stage3Folder() => Newest("stage3-*", 16);

    private static ShipCapture? _stage4;

    /// <summary>Stage 4 of the newest captures/stage4-* folder (M5 step 12l: log-stage.lua segments 23-31, continued from the stage
    /// 3 capture's state at frame 60,000; docs/stage4-findings.md section 0): from its setup (the first step in mode 5, frame 61,163)
    /// through the stage-clear step (mode $0B, frame 81,540), loaded once per test run; null if there is none (tests skip). A side
    /// view like stage 2, with the camera and the water (ShipReplay.NewSideViewRun); segment 32 holds stage 5 and is not read.</summary>
    public static ShipCapture? Stage4() => _stage4 ??= LoadStage(Stage4Folder(), 23, 31, toTheEnd: false) is { } c ? c with { SideView = true, Water = true } : null;

    /// <summary>The newest captures/stage4-* folder with a stage-23.csv (its video-memory dumps and screenshots sit beside), or null.</summary>
    public static string? Stage4Folder() => Newest("stage4-*", 23);

    private static ShipCapture? _stage5;

    /// <summary>Stage 5 (M5 step 12w, docs/stage5-findings.md section 0): segment 32 of the newest captures/stage4-* folder (frames
    /// 82,517-85,016; stage 5's mode 5 begins at 82,414, before it, so its first step is already in play) followed by segments 33-38 of
    /// the newest captures/stage5-* folder (85,017-100,017), cut from the first step in mode 5 through the stage-clear step (mode $0B,
    /// frame 97,312); null if either is missing (tests skip). A top view like stage 3.</summary>
    public static ShipCapture? Stage5()
    {
        if (_stage5 != null) return _stage5;
        var four = Newest("stage4-*", 32);
        var five = Newest("stage5-*", 33);
        if (four == null || five == null) return null;
        var files = new List<string> { Path.Combine(four, "stage-32.csv") };
        for (int n = 33; File.Exists(Path.Combine(five, $"stage-{n}.csv")); n++) files.Add(Path.Combine(five, $"stage-{n}.csv"));
        var all = Load(files);
        var steps = all.Steps.ToList();
        int start = steps.FindIndex(s => s.Word(0x32) == 5);
        int end = start < 0 ? -1 : steps.FindIndex(start, s => s.Word(0x32) is not (5 or 6)) + 1;
        if (start < 0 || end <= 0) return null;
        return _stage5 = all.Part(start, end) with { TopViewSetup = true, Lava = true };
    }

    /// <summary>The newest captures/stage5-* folder with a stage-33.csv (its video-memory dumps and screenshots sit beside), or null.</summary>
    public static string? Stage5Folder() => Newest("stage5-*", 33);

    private static ShipCapture? _stage6;

    /// <summary>Stage 6 (M5 step 12af-12ag, docs/stage6-findings.md section 0): segment 38 of the newest captures/stage5-* folder (97,518-100,017;
    /// stage 6's mode 5 begins at 98,029, play at 98,131) followed by segments 39-56 of the newest captures/stage6-* folder (100,018-145,017),
    /// cut from the first step in mode 5 through the stage-clear step (mode $0B, frame 138,324; mode $0C, the ending, follows and is not
    /// read); null if either folder is missing (tests skip). A side view like stages 2 and 4.</summary>
    public static ShipCapture? Stage6()
    {
        if (_stage6 != null) return _stage6;
        var five = Newest("stage5-*", 38);
        var six = Newest("stage6-*", 39);
        if (five == null || six == null) return null;
        var files = new List<string> { Path.Combine(five, "stage-38.csv") };
        for (int n = 39; File.Exists(Path.Combine(six, $"stage-{n}.csv")); n++) files.Add(Path.Combine(six, $"stage-{n}.csv"));
        var all = Load(files);
        var steps = all.Steps.ToList();
        int start = steps.FindIndex(s => s.Word(0x32) == 5);
        int end = start < 0 ? -1 : steps.FindIndex(start, s => s.Word(0x32) is not (5 or 6)) + 1;
        if (start < 0 || end <= 0) return null;
        return _stage6 = all.Part(start, end) with { SideView = true, Six = true };
    }

    /// <summary>The newest captures/stage6-* folder with a stage-39.csv (its video-memory dumps and screenshots sit beside), or null.</summary>
    public static string? Stage6Folder() => Newest("stage6-*", 39);

    /// <summary>M6 step 6: one run of the newest captures/weapons-* folder (log-stage.lua with AXELAY_LOADOUT and AXELAY_WEAPON_TEST):
    /// s2a/s2b stage 2 (side view, segments 6-7, from the stage 1 capture's state at 17,500), s3a/s3b stage 3 (top view, segments
    /// 16-17, from stage 2's at 42,500); from the stage's setup to the last step. Null when missing (tests skip).</summary>
    public static ShipCapture? Weapons(string run)
    {
        var captures = Path.Combine(RepoRoot(), "captures");
        if (!Directory.Exists(captures)) return null;
        bool side = run.StartsWith("s2");
        int first = side ? 6 : 16;
        var folder = Directory.GetDirectories(captures, "weapons-*").Select(d => Path.Combine(d, run))
            .Where(d => File.Exists(Path.Combine(d, $"stage-{first}.csv"))).OrderByDescending(d => d).FirstOrDefault();
        var capture = LoadStage(folder, first, first + 1, toTheEnd: true);
        return capture == null ? null : side ? capture with { SideView = true } : capture with { TopViewSetup = true };
    }

    /// <summary>Segments first..last of a log-stage folder, from the first step in mode 5 through the next step in a mode other than
    /// 5 and 6 (the stage clear), or to the last step.</summary>
    private static ShipCapture? LoadStage(string? folder, int first, int last, bool toTheEnd)
    {
        if (folder == null) return null;
        var files = new List<string>();
        for (int n = first; n <= last && File.Exists(Path.Combine(folder, $"stage-{n}.csv")); n++) files.Add(Path.Combine(folder, $"stage-{n}.csv"));
        var all = Load(files);
        var steps = all.Steps.ToList();
        int start = steps.FindIndex(s => s.Word(0x32) == 5);
        int end = start < 0 ? -1 : toTheEnd ? steps.Count : steps.FindIndex(start, s => s.Word(0x32) is not (5 or 6)) + 1;
        if (start < 0 || end <= 0) return null;
        return all.Part(start, end);
    }

    private static string? Newest(string pattern, int firstSegment = 6)
    {
        var captures = Path.Combine(RepoRoot(), "captures");
        return Directory.Exists(captures)
            ? Directory.GetDirectories(captures, pattern).Where(d => File.Exists(Path.Combine(d, $"stage-{firstSegment}.csv")))
                .OrderByDescending(Path.GetFileName).FirstOrDefault()
            : null;
    }

    /// <summary>The newest captures/stage2-* folder with a stage-6.csv (its video-memory dumps sit beside), or null.</summary>
    public static string? Stage2Folder() => Newest("stage2-*");

    /// <summary>The level captures' names (M6 step 9) and the level each plays.</summary>
    public static readonly IReadOnlyDictionary<string, int> Levels = new Dictionary<string, int> { ["easy"] = 0, ["hard"] = 2, ["beyond"] = 3 };

    private static readonly Dictionary<string, ShipCapture?> _levels = [];

    /// <summary>The newest captures/level-*/&lt;level&gt; folder (easy, hard, beyond) with a stage-0.csv, or null.</summary>
    public static string? LevelFolder(string level)
    {
        var captures = Path.Combine(RepoRoot(), "captures");
        return Directory.Exists(captures)
            ? Directory.GetDirectories(captures, "level-*").Select(d => Path.Combine(d, level))
                .Where(d => File.Exists(Path.Combine(d, "stage-0.csv"))).OrderByDescending(d => d).FirstOrDefault()
            : null;
    }

    /// <summary>M6 step 9: stage <paramref name="stage"/> (1-6) of a level capture (<see cref="LevelFolder"/>: log-stage.lua from a new game at
    /// that level through all six stages, docs/flow-findings.md section 11): from the stage's first step in mode 5 through its stage-clear step,
    /// with the flags of that stage's normal capture; null when the capture does not reach the clear (tests skip).</summary>
    public static ShipCapture? Level(string level, int stage)
    {
        ShipCapture? all;
        lock (_levels)
        {
            if (!_levels.TryGetValue(level, out all))
            {
                var folder = LevelFolder(level);
                var files = new List<string>();
                // finished segments only (each leaves the next one's state), so a capture still being made can be replayed as far as it goes
                for (int n = 0; folder != null && File.Exists(Path.Combine(folder, $"stage-state-{n + 1}.txt")); n++) files.Add(Path.Combine(folder, $"stage-{n}.csv"));
                _levels[level] = all = files.Count > 0 ? Load(files) : null;
            }
        }
        if (all == null) return null;
        var steps = all.Steps.ToList();
        int start = -1, end = 0;
        for (int k = 0; k < stage; k++)
        {
            start = steps.FindIndex(end, s => s.Word(0x32) == 5);
            if (start < 0) return null;
            end = steps.FindIndex(start, s => s.Word(0x32) is not (5 or 6)) + 1;
            if (end <= 0) return null;
        }
        var part = all.Part(start, end);
        return stage switch
        {
            2 => part with { SideView = true },
            3 => part with { TopViewSetup = true },
            4 => part with { SideView = true, Water = true },
            5 => part with { TopViewSetup = true, Lava = true },
            6 => part with { SideView = true, Six = true },
            _ => part,
        };
    }

    /// <summary>A side-view stage's capture (<see cref="Stage2"/>): <see cref="ShipReplay"/> builds a side-view run from its setup
    /// step (<see cref="SetupIndex"/>) and runs the steps after it.</summary>
    public bool SideView { get; init; }

    /// <summary>Stage 4: a side-view stage with the camera and the water (<see cref="Stage4Water"/>).</summary>
    public bool Water { get; init; }

    /// <summary>Stage 3: a top-view stage entered from stage 2, with a setup step like stage 2's (<see cref="SetupIndex"/>).</summary>
    public bool TopViewSetup { get; init; }

    /// <summary>Stage 5 (top view with the lava routine; ShipReplay.NewStage5Run).</summary>
    public bool Lava { get; init; }

    /// <summary>Stage 6 (side view with its own camera, star rows and colours; ShipReplay.NewStage6Run).</summary>
    public bool Six { get; init; }

    /// <summary>Stage 2's setup step ($00:DDD7: positions back to 0 and the trigger flag cleared, after stage 1's leftovers in
    /// mode 5); the run starts after it.</summary>
    public int SetupIndex => SideView || TopViewSetup ? Steps.ToList().FindIndex(s => s.Word(0x080C) == 0 && s.Word(0x081E) == 0) : -1;

    /// <summary>False for captures made with lives free (log-stage.lua AXELAY_LIVES=free): the replay then holds no lives.</summary>
    public bool HoldsLives { get; init; } = true;

    /// <summary>The CSV files the capture was read from (M7: the sound capture of the same run sits under captures/pushes-*/ by folder name).</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>Applied to the run after <see cref="ShipReplay.NewRun"/> made it from the capture: the part after a continue starts as
    /// <see cref="GameProgress.Start"/> says (score, hi score, extend, lives), not as the capture shows.</summary>
    public Action<StageRun>? Prepare { get; init; }

    private static ShipCapture? _death;

    /// <summary>The whole newest death capture (captures/death-*: log-stage.lua with AXELAY_LIVES=free from stage 1's start,
    /// M4 step 11: three deaths, game over, continue, the stage again), loaded once per test run; null if there is none.</summary>
    public static ShipCapture? Death()
    {
        if (_death != null) return _death;
        var captures = Path.Combine(RepoRoot(), "captures");
        var folder = Directory.Exists(captures)
            ? Directory.GetDirectories(captures, "death-*").Where(d => File.Exists(Path.Combine(d, "stage-0.csv")))
                .OrderByDescending(Path.GetFileName).FirstOrDefault()
            : null;
        if (folder == null) return null;
        var files = new List<string>();
        for (int n = 0; File.Exists(Path.Combine(folder, $"stage-{n}.csv")); n++) files.Add(Path.Combine(folder, $"stage-{n}.csv"));
        return _death = Load(files) with { HoldsLives = false };
    }

    /// <summary>Steps [from, to) of this capture, with their writes.</summary>
    public ShipCapture Part(int from, int to)
    {
        int first = Steps[from].Frame, end = to < Steps.Count ? Steps[to].Frame : int.MaxValue;
        return this with { Steps = Steps.Skip(from).Take(to - from).ToList(), Writes = Writes.Where(w => w.Frame >= first && w.Frame < end).ToList() };
    }

    public static ShipCapture Load(string path) => Load([path]);

    /// <summary>Reads one capture made of one or more files in order (log-stage segments continue each other).</summary>
    public static ShipCapture Load(IEnumerable<string> paths)
    {
        var settings = new List<int>();
        var steps = new List<ShipStep>();
        var frames = new Dictionary<int, ShipFrame>();
        var writes = new List<ShipWrite>();
        (ushort, ushort, byte[], int, uint)? pendingHook = null;
        foreach (var line in paths.SelectMany(File.ReadLines))
        {
            var f = line.Split(',');
            switch (f[0])
            {
                case "h": settings.AddRange(f.Skip(2).Select(v => Convert.ToInt32(v, 16))); break;
                case "k":
                    pendingHook = (Convert.ToUInt16(f[2], 16), Convert.ToUInt16(f[3], 16), Convert.FromHexString(f[4]),
                        f.Length > 5 ? Convert.ToInt32(f[5], 16) : -1, f.Length > 6 ? Convert.ToUInt32(f[6], 16) : 0);
                    break;
                case "l":
                    steps.Add(new ShipStep(f) { Hook = pendingHook });
                    pendingHook = null;
                    break;
                case "o":
                    steps[^1].Objects = f[2].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => p.Split(':')).ToDictionary(p => int.Parse(p[0]), p => Convert.FromHexString(p[1]));
                    break;
                case "b": steps[^1].Sprites = Convert.FromHexString(f[2] + f[3]); break;
                case "e": steps[^1].AddStageRow(f); break;
                case "a": steps[^1].Alternate = Convert.ToUInt16(f[2], 16); break;
                case "c":
                    steps[^1].PaletteChanges = f[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(':'))
                        .Select(p => (int.Parse(p[0]), Convert.ToUInt16(p[1], 16))).ToList();
                    break;
                case "w":
                    writes.Add(new ShipWrite(int.Parse(f[1]), Convert.ToInt32(f[2], 16), Convert.ToInt32(f[3], 16), Convert.ToInt32(f[4], 16)));
                    break;
                case "f":
                    frames[int.Parse(f[1])] = new ShipFrame(int.Parse(f[1]), Convert.ToUInt16(f[2], 16), int.Parse(f[3]), int.Parse(f[4]), int.Parse(f[5]));
                    break;
            }
        }
        return new ShipCapture(settings, steps, frames, writes) { Files = [.. paths] };
    }
}

/// <summary>Stage 1 data from the base pack, as the host passes it to the Core (test only; Core knows no packs).</summary>
public static class Stage1Pack
{
    public static (ScrollSetup Setup, List<ScriptRecord> Records, ScrollFile Data, MotionTables Tables, StageGrid Bg1, int Bg1FirstRowRead,
        byte[] Ground, SpriteDefinitions Sprites) Load()
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage1");
        var data = pack.Scroll("stage1", stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel);
        var records = pack.ReadJson<ScriptFile>($"stages/stage1/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var t = pack.Tables() ?? throw new InvalidDataException("the base pack has no tables.json");
        var bg1 = pack.Layer("stage1", stage.Layers[0]);
        var ground = pack.Ground("stage1", stage) ?? throw new InvalidDataException("the base pack has no ground.json");
        return (setup, records, data, new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective) { WindLaser = t.WindLaser is { } windLaser ? System.Convert.FromHexString(windLaser) : null }, bg1,
            stage.Layers[0].FirstRowRead, ground.Tiles.Select(b => (byte)b).ToArray(), Sprites(pack));
    }

    /// <summary>The pack's enemy tables (enemies.json, M4) as the Core takes them.</summary>
    /// <summary>The blocks script sub-command $0A writes into the ground table (ground.json loads, M4), by argument.</summary>
    public static Dictionary<int, (int FirstTile, byte[] Tiles)> GroundLoads()
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var ground = pack.Ground("stage1", pack.Stage("stage1")) ?? throw new InvalidDataException("the base pack has no ground.json");
        return (ground.Loads ?? []).ToDictionary(l => l.Argument, l => (l.FirstTile, l.Tiles.Select(b => (byte)b).ToArray()));
    }

    public static Enemies.EnemyData Enemies()
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var e = pack.Enemies() ?? throw new InvalidDataException("the base pack has no enemies.json");
        return new(e.Kinds.Select(k => new Enemies.EnemyKind(k.HalfWidth, k.HalfHeight, k.HitPoints, k.Placement)).ToList(), e.FirstType,
            e.Deaths.Select(d => new Enemies.EnemyDeath(d.Score, d.Sound, d.Explosion)).ToList(), e.DeathSounds, e.Angles,
            e.Tables?.ToDictionary(t => t.Key, t => (IReadOnlyList<int>)t.Value.Values));
    }

    /// <summary>The pack's sprite definitions as the Core draws them (as the game's StageSession builds them).</summary>
    public static SpriteDefinitions Sprites(Pack pack) => new(pack.ReadJson<FramesFile>("frames.json").Definitions.ToDictionary(
        d => SpriteDefinitions.Key(d.Address),
        d => (IReadOnlyList<SpritePiece>)d.Pieces.Select(p => new SpritePiece((sbyte)p.Dy, (sbyte)p.Dx, (ushort)(p.Tile & 0xFF |
            ((p.FlipY ? 0x80 : 0) | (p.FlipX ? 0x40 : 0) | p.Priority << 4 | p.Palette << 1 | p.Tile >> 8) << 8))).ToList()));
}

/// <summary>
/// Drives the port's stage through a log-ship capture step by step, with the stand-ins for code that is not ported yet
/// (all in one place, each with the original routine it replaces):
/// - lives held at 3 (the capture script does that);
/// - at the enemy hook ($02:C4C8, M4): the random state the ship's code found;
/// - before the player-object loop: the random state the loop found (the port's own state is counted as a mismatch if it
///   differs: <see cref="RandomMismatches"/>) and the hit bytes the enemies set on shots;
/// - after the step: the ship's hit byte and knock-back velocity, written by the enemy collision after the ship (M4).
/// </summary>
public sealed class ShipReplay
{
    public ShipCapture Capture { get; }
    public StageRun Run { get; }

    /// <summary>Steps where the port's random state before the object loop differed from the original's.</summary>
    public List<string> RandomMismatches { get; } = [];

    /// <summary>Steps where the port's random state before the ship (after the previous step and this step's bullets) differed
    /// from the original's (the state is then set from the capture).</summary>
    public List<string> ShipRandomMismatches { get; } = [];

    /// <summary>Such mismatches not counted because code not ported yet ran since the last check.</summary>
    public int ShipRandomExcused { get; private set; }

    private bool _unportedSinceRandomCheck;

    /// <summary>Code not ported yet ran since the random state was last set from the capture (it may have drawn).</summary>
    public bool UnportedRan => _unportedSinceRandomCheck;

    /// <summary>The harness took something over from the capture that code not ported yet made (it may have drawn random numbers).</summary>
    public void NoteUnported() => _unportedSinceRandomCheck = true;

    /// <summary>Ship hits taken from the capture.</summary>
    public int ShipHits { get; private set; }

    private ShipStep? _current, _previous;

    /// <summary>$BA as the run starts (M6 step 9; null for captures without "a" rows, which keep the builders' phase): the setup step's for
    /// runs that start after it; for runs that start with step 0, the value before it (step 0's, flipped when the next step flips it again).</summary>
    public static ushort? StartAlternate(ShipCapture capture)
    {
        int at = capture.SetupIndex;
        if (at >= 0) return capture.Steps[at].Alternate;
        if (capture.Steps.Count < 2 || capture.Steps[0].Alternate is not { } first || capture.Steps[1].Alternate is not { } second) return null;
        return first != second ? (ushort)(first ^ 8) : first;
    }

    public ShipReplay(ShipCapture capture)
    {
        Capture = capture;
        Run = capture.Six ? NewStage6Run(capture) : capture.SideView ? NewSideViewRun(capture) : capture.Lava ? NewStage5Run(capture) : capture.TopViewSetup ? NewStage3Run(capture) : NewRun(capture);
        if (StartAlternate(capture) is { } alternate) Run.Offsets.Alternate = alternate;
        capture.Prepare?.Invoke(Run);
        Run.SoundTables = SoundCapture.Tables();
        Sounds = SoundCapture.ForStage(capture.Files);
        Run.AfterEnemies = () =>
        {
            if (_current?.Hook is not { } k) return;
            // what the previous step's enemies, script and collisions and this step's bullets drew (checked, then set); not
            // counted when a stand-in ran or a record was adopted since the last check (code not ported yet may draw)
            if (Run.Rng.State != k.RngAtShip && _previous?.Hook != null)
            {
                if (_unportedSinceRandomCheck) ShipRandomExcused++;
                else ShipRandomMismatches.Add($"frame {_current.Frame}: original ${k.RngAtShip:X4}, port ${Run.Rng.State:X4}");
            }
            _unportedSinceRandomCheck = false;
            Run.Rng.State = k.RngAtShip;
        };
        // enemy stand-ins (M4): a record whose type has no ported code is set from the capture where its handler would run
        Run.Enemies.StandIn = (pool, slot) =>
        {
            StandIns++;
            string name = $"{(pool == Run.Enemies.PoolA ? "A" : "B")}{pool.Slots[slot].Kind:X2}";
            StandInTypes[name] = StandInTypes.GetValueOrDefault(name) + 1;
            _unportedSinceRandomCheck = true;
            if (pool == Run.Enemies.PoolB) _enemyStandInRan = true;
            // a record ported code made this step, reached by the loop later in the same step: the original must have it too
            bool poolA = pool == Run.Enemies.PoolA;
            var r = pool.Slots[slot];
            if (_freeAtStart.Contains((poolA, slot)) && MadeByPortedCode.Contains((poolA, r.Kind)) && SpawnMisses.Count < 15)
            {
                bool live = _current!.Objects.TryGetValue(RowIndex(pool, slot), out var bytes);
                if (!live || (bytes![0] | bytes[1] << 8) != r.Kind)
                    SpawnMisses.Add($"frame {_current.Frame}: {(poolA ? "A" : "B")}{slot} type ${r.Kind:X2} made in the port, " +
                                    (live ? $"type ${bytes![0] | bytes[1] << 8:X2} in the original" : "not in the original"));
            }
            // stage 5: the record freed in the enemy loop and taken again by a script object whose init is ported: leave the slot free, the ported init takes it (its choice of slot is compared)
            if (Capture.Lava && !poolA && _current!.Objects.TryGetValue(RowIndex(pool, slot), out var reused)
                && (reused[0] | reused[1] << 8) != r.Kind && Run.Enemies.IsInitPorted(reused[0] | reused[1] << 8)) { r.Free(); return; }
            ushort oldKind = r.Kind;
            CopyFromCapture(pool, slot);
            // stage 6: the base machine group's $2D (step 12ak) pulls the ship at the end of its step ($05:B496-B558), before ported types
            // later in the loop aim at it (a turret $1B at 116,215): the stand-in runs the ported pull on the record it took from the capture
            // a stand-in that died into a burst blast drew its three offsets in the original ($02:BD5B); ported code later in the loop needs those draws used
            if (Capture.Lava && !poolA && oldKind != r.Kind && r.Kind == Run.Enemies.Explosion(Axelay.Core.Enemies.EnemySystem.BurstExplosion) && r.Vx == 0x14)
                for (int d = 0; d < 3; d++) Run.Rng.Next();

        };
        // a script object whose init is not ported takes the pool-B record its init would (the next free one from the pointer,
        // as $03:B613 and $02:AEAD do), so a ported init later in the same step gets the next one as in the original (a $8D
        // made before an $A2 at frame 7,638); the bytes come from the capture before the collisions (AdoptEnemies, which frees
        // it if the original has nothing there). Only for types whose step is not ported either: the script's $65 (frame
        // 7,550; its init is not $64's pods') makes no pool-B record there
        Run.Enemies.StandInInit = record =>
        {
            if (Run.Enemies.IsPorted(Run.Enemies.PoolB, record.Type)) return;
            _standInInitRan = true;   // what it makes is adopted, as a stand-in's records are
            int s = -1;
            if (Capture.Water && record.Type == 0xB2) return;   // type $B2 makes no pool-B record (stage 4 findings section 5; step 12q)
            if (Capture.Six && record.Type == 0x95) return;   // type $95 makes no pool-B record: its state lives in the words $0618 and $0630 (stage 6 findings section 12)
            if (Capture.Lava && record.Type == 0x50) return;   // type $50 makes no pool-B record (pool A $06 and $24 follow in the capture, frames 91,559 on; stage 5 findings section 10)
            if (Capture.TopViewSetup || Capture.Water)
            {
                // stages 3 and 4: the types' creators take their records from different ends of the pool ($DF and $DD from the last, others
                // from the first: $03:C99B against $02:AEAD), a rule that belongs to each type's own port; the stand-in takes the
                // record the capture shows a new one of this type in
                for (int k = 0; k < Run.Enemies.PoolB.Count && s < 0; k++)
                    if (Run.Enemies.PoolB.Slots[k].IsFree && _kindAtStart[k] != record.Type && _scriptSlots.All(p => p.Slot != k)
                        && _current!.Objects.TryGetValue(RowIndex(Run.Enemies.PoolB, k), out var o) && (o[0] | o[1] << 8) == record.Type) s = k;
                if (s >= 0) Run.Enemies.PoolB.Slots[s].Kind = (ushort)record.Type;
            }
            if (s < 0 && Capture.Lava)
            {
                // stage 5: the creator took a record the enemy loop freed earlier in the step (a $96 that died, then the script's new one in its slot): the stand-in copy already holds the capture's end-of-step record there, so the slot is one the port holds as this type and the original has this type in; which of several such slots the allocator chose is the ported type's to check (steps 12z-12ab)
                for (int k = 0; k < Run.Enemies.PoolB.Count && s < 0; k++)
                    if (!Run.Enemies.PoolB.Slots[k].IsFree && Run.Enemies.PoolB.Slots[k].Kind == record.Type && _scriptSlots.All(p => p.Slot != k)
                        && _current!.Objects.TryGetValue(RowIndex(Run.Enemies.PoolB, k), out var o) && (o[0] | o[1] << 8) == record.Type) s = k;
                if (s >= 0) { _scriptSlots.Add((s, record.Type)); ReusedScriptSlots++; return; }
            }
            if (s < 0) s = Run.Enemies.PoolB.Allocate();
            if (s >= 0) Run.Enemies.PoolB.Slots[s].Kind = (ushort)record.Type;
            _scriptSlots.Add((s, record.Type));
        };
        Run.BeforeCollisions = AdoptEnemies;
        Run.BeforePlayerObjects = () =>
        {
            if (_current?.Hook is not { } k) return;
            if (Run.Rng.State != k.RngAtObjects && RandomMismatches.Count < 20)
                RandomMismatches.Add($"frame {_current.Frame}: original ${k.RngAtObjects:X4}, port ${Run.Rng.State:X4}");
            Run.Rng.State = k.RngAtObjects;
        };

    }

    /// <summary>Script objects whose init is a stand-in, made this run (each takes the next free pool-B record from the pointer).</summary>
    public int ScriptObjects { get; private set; }

    /// <summary>Stage 5: script objects that took a pool-B slot the port already held as the same type (freed earlier in the original's step).</summary>
    public int ReusedScriptSlots { get; private set; }

    /// <summary>Script objects whose pool-B record the original does not hold that type at the end of the step (pool allocation).</summary>
    public List<string> ScriptSlotMisses { get; } = [];

    private readonly List<(int Slot, int Type)> _scriptSlots = [];
    private readonly ushort[] _kindAtStart = new ushort[64];

    /// <summary>The level ($1E3A) the capture's "h" row logged (M6 step 9: the level captures); 1 (normal) for captures without one.</summary>
    public static int CapturedLevel(ShipCapture capture) => capture.Settings.Count > 3 ? capture.Settings[3] : 1;

    /// <summary>A side-view StageRun (stage 2) from the capture's setup step: the base pack's stage 2 data, the save state's button
    /// map and rapid fire 2 (the capture has no "h" row; stage 1's capture, made from the same save state, shows these), the
    /// clock, random state, loadout, input, offsets, records and score as the setup step left them, and the ship fields a spawn
    /// keeps from stage 1.</summary>
    public static StageRun NewSideViewRun(ShipCapture capture)
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        string name = capture.Water ? "stage4" : "stage2";
        var stage = pack.Stage(name);
        var data = pack.SideScroll(name, stage)!;
        var setup = capture.Water
            ? new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
                data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
                SideView: true, TriggerOnBg1: true, FetchShift: data.FetchShift, Bg2StopDistance: data.Bg2StopDistance)
            : new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
                data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
                SideView: true);
        var records = pack.ReadJson<ScriptFile>($"stages/{name}/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var t = pack.Tables()!;
        var tables = new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective) { WindLaser = t.WindLaser is { } windLaser ? System.Convert.FromHexString(windLaser) : null };
        var bg1 = pack.Layer(name, stage.Layers[0]);
        var groundFile = pack.Ground(name, stage)!;
        var ground = groundFile.Tiles.Select(b => (byte)b).ToArray();

        int at = capture.SetupIndex;
        var first = capture.Steps[at];
        var loadout = Enumerable.Range(0, 5).Select(k => (ushort)(first.Word(0x0330 + 2 * k) & 0x7F)).ToList();
        var run = new StageRun(setup, records, tables, Stage1Pack.Sprites(pack), new ButtonMap(), rapidFire: 2, loadout,
            clock: first.Word(0xD6), random: capture.Steps[at - 1].Word(0x56), enemies: Stage1Pack.Enemies(), difficulty: CapturedLevel(capture),
            beforeSpawn: ship => ship.LoadLeftovers(first.Word(0x1016), first.Byte(0x1010), first.Byte(0x1011), first.Word(0x0322)),
            paletteRequest: capture.Water ? 6 : null,   // $00:E812 asks for 6
            water: capture.Water ? new Stage4Water(data.CameraStart!.Value, t.SineE129, data.WaterColours!) : null)
            { StageIndex = capture.Water ? 3 : 1 };
        if (capture.Water) run.Offsets.Alternate = 8;   // $BA is not in the capture: the phase that fits (stage 4 findings section 10)
        run.SetSideViewGround((x, y) => (ushort)bg1.EntryAt(x, y), bg1.WidthInTiles, ground, capture.Water ? 16 : 8,
            capture.Water ? (groundFile.Loads ?? []).ToDictionary(l => l.Argument, l => (l.FirstTile, l.Tiles.Select(b => (byte)b).ToArray())) : null);
        run.Input.Carry((Pad)first.Word(0x0E70), (Pad)first.Word(0x0E72), first.Word(0x0E7C));
        run.Offsets.Load(first.Word(0x74), first.Word(0x76), first.Word(0x7A), first.Word(0x7C));
        run.SectionMode = run.Enemies.SectionMode = first.Word(0x0600);
        foreach (var (row, bytes) in first.Objects)
        {
            if (row is >= 1 and <= PlayerObjects.Count) run.Objects.Slots[row - 1].FromBytes(bytes);
            foreach (var pool in new[] { run.Enemies.PoolA, run.Enemies.PoolB })
                for (int s = 0; s < pool.Count; s++) if (RowIndex(pool, s) == row) pool.Slots[s].FromBytes(bytes);
        }
        if (first.Effects.Length > 0) run.Effects.FromBytes(first.Effects);
        run.EnemyTileFrame = first.Word(0x62);
        run.Score.Value = CapturedScore(first);
        run.Score.HiScore = CapturedHiScore(first);
        run.Score.NextExtend = CapturedExtend(first);
        return run;
    }

    /// <summary>Stage 6 (M5 step 12ai, docs/stage6-findings.md section 12): a side-view run from the capture's setup step with the pack's stage 6 (two-part scroll, the
    /// space part's BG1 as the ground), its camera, star rows and colours, and the palette request the setup step left.</summary>
    public static StageRun NewStage6Run(ShipCapture capture)
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage("stage6");
        var data = pack.SideScroll("stage6", stage)!;
        var ph = data.Phases!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
            SideView: true, FetchShift: data.FetchShift,
            Stage6: new Stage6Phases(ph.BaseStart, ph.BaseBg1Speed, ph.BaseBg2Speed, ph.BaseTrigger, ph.BaseBg2SpeedAfter, ph.MainOffSpeed, ph.MainOnSpeed, ph.Bg2StopPosition, ph.Bg2Creep));
        var records = pack.ReadJson<ScriptFile>($"stages/stage6/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var t = pack.Tables()!;
        var tables = new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective) { WindLaser = t.WindLaser is { } windLaser ? System.Convert.FromHexString(windLaser) : null };
        var bg1 = pack.Layer("stage6", stage.Layers[0]);
        var groundFile = pack.Ground("stage6", stage)!;
        var ground = groundFile.Tiles.Select(b => (byte)b).ToArray();
        var enemies = Stage1Pack.Enemies();
        int at = capture.SetupIndex;
        var first = capture.Steps[at];
        var loadout = Enumerable.Range(0, 5).Select(k => (ushort)(first.Word(0x0330 + 2 * k) & 0x7F)).ToList();
        var colours = new Stage6Colours(enemies.Table("colours6lo"), enemies.Table("colours6hi"));
        var run = new StageRun(setup, records, tables, Stage1Pack.Sprites(pack), new ButtonMap(), rapidFire: 2, loadout,
            clock: first.Word(0xD6), random: capture.Steps[at - 1].Word(0x56), enemies: enemies, difficulty: CapturedLevel(capture),
            beforeSpawn: ship => ship.LoadLeftovers(first.Word(0x1016), first.Byte(0x1010), first.Byte(0x1011), first.Word(0x0322)),
            paletteRequest: first.Word(0xD2), stage6: new Stage6Picture(colours)) { StageIndex = 5 };
        var bg2 = pack.Layer("stage6", stage.Layers[1]);
        run.SetSideViewGround((x, y) => (ushort)bg1.EntryAt(x, y), bg1.WidthInTiles, ground, 16,
            (groundFile.Loads ?? []).ToDictionary(l => l.Argument, l => (l.FirstTile, l.Tiles.Select(b => (byte)b).ToArray())),
            bg2MapEntry: HullGround.Bg2Map(bg2.EntryAt, (x, y) => bg2.MetatileEntry(0, x, y)), bg2WidthInTiles: bg2.WidthInTiles + HullGround.Bg2LayerOffsetInTiles);
        var baseBg1 = pack.Layer("stage6", stage.Layers[2]);   // the base part's BG1 (column 0 = stage column 120 = tile column 480)
        run.SetBaseGround((x, y) => x >= 480 ? (ushort)baseBg1.EntryAt(x - 480, y) : (ushort)0, 480 + baseBg1.WidthInTiles);
        run.Input.Carry((Pad)first.Word(0x0E70), (Pad)first.Word(0x0E72), first.Word(0x0E7C));
        run.Offsets.Load(first.Word(0x74), first.Word(0x76), first.Word(0x7A), first.Word(0x7C));
        run.Offsets.Alternate = 8;   // $BA is not in the capture: the phase that fits (the turret $1B, stage 6 findings section 14)
        run.SectionMode = run.Enemies.SectionMode = first.Word(0x0600);
        run.HScroll.Quarter = first.Word(0x0602);
        run.Six!.Camera.Seed(first.Word(0x58), first.Word(0x5A), first.Word(0x1E22), first.Word(0x1E26));
        foreach (var (row, bytes) in first.Objects)
        {
            if (row is >= 1 and <= PlayerObjects.Count) run.Objects.Slots[row - 1].FromBytes(bytes);
            foreach (var pool in new[] { run.Enemies.PoolA, run.Enemies.PoolB })
                for (int s = 0; s < pool.Count; s++) if (RowIndex(pool, s) == row) pool.Slots[s].FromBytes(bytes);
        }
        if (first.Effects.Length > 0) run.Effects.FromBytes(first.Effects);
        run.EnemyTileFrame = first.Word(0x62);
        run.Score.Value = CapturedScore(first);
        run.Score.HiScore = CapturedHiScore(first);
        run.Score.NextExtend = CapturedExtend(first);
        return run;
    }

    /// <summary>A top-view StageRun for stage 3 from the capture's setup step (as <see cref="NewSideViewRun"/>): the base pack's stage 3
    /// data (BG1 as the ground, the ground table and its loads, the scroll setup of step 12c), palette request 9, the save state's
    /// button map and rapid fire 2 (no "h" row in the capture), and the state the setup step left.</summary>
    public static StageRun NewStage3Run(ShipCapture capture) => NewTopViewRun(capture, "stage3", 9, 2);

    /// <summary>Stage 5 (M5 step 12y): the same builder with the pack's stage 5, palette request $0A ($00:E057 leaves $D2 = 10), stage index 4 and the lava routine.</summary>
    public static StageRun NewStage5Run(ShipCapture capture) => NewTopViewRun(capture, "stage5", 10, 4);

    private static StageRun NewTopViewRun(ShipCapture capture, string name, int paletteRequest, int stageIndex)
    {
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var stage = pack.Stage(name);
        var data = pack.Scroll(name, stage)!;
        var setup = new ScrollSetup(data.Layers[0].StartSpeed, data.Layers[0].SpeedAfterTrigger, data.Layers[1].SpeedAfterTrigger,
            data.TriggerDistance, data.Ramps.Select(r => new SpeedRamp(r.Target, r.Step)).ToList(), data.Brightness, data.FadeStepsPerLevel,
            Bg2StartSpeed: data.Layers[1].StartSpeed, TriggerOnBg1: data.TriggerLayer == "bg1",
            HorizontalRange: data.HorizontalRange, HorizontalBase: data.HorizontalBase);
        var records = pack.ReadJson<ScriptFile>($"stages/{name}/{stage.Script}").Records
            .Select(r => new ScriptRecord(r.Position, r.LevelFlags, r.Kind == "command", r.Type, r.Argument)).ToList();
        var t = pack.Tables()!;
        var tables = new MotionTables(t.SineE129, t.SineE329, t.SineE529, t.Perspective) { WindLaser = t.WindLaser is { } windLaser ? System.Convert.FromHexString(windLaser) : null };
        var bg1 = pack.Layer(name, stage.Layers[0]);
        var groundFile = pack.Ground(name, stage)!;
        int at = capture.SetupIndex;
        bool fromStart = at < 0;   // stage 5: the capture starts in the fly-in, one step after the setup (position -16): the run starts before step 0, in the spawn state (the ship and the enemies wait during the fly-in)
        if (fromStart) at = 0;
        var first = capture.Steps[at];
        var loadout = Enumerable.Range(0, 5).Select(k => (ushort)(first.Word(0x0330 + 2 * k) & 0x7F)).ToList();
        var run = new StageRun(setup, records, tables, Stage1Pack.Sprites(pack), new ButtonMap(), rapidFire: 2, loadout,
            clock: (ushort)(first.Word(0xD6) - (fromStart ? 1 : 0)), random: capture.Steps[fromStart ? 0 : at - 1].Word(0x56), enemies: Stage1Pack.Enemies(), difficulty: CapturedLevel(capture),
            beforeSpawn: ship => ship.LoadLeftovers(first.Word(0x1016), first.Byte(0x1010), first.Byte(0x1011), first.Word(0x0322)),
            paletteRequest: paletteRequest,
            lava: name == "stage5" ? new Stage5Lava(t.SineE129, data.Lava!.Pulse, data.Lava.Forward, data.Lava.Reverse, data.Lava.FlatLines, data.Lava.StartPhase, data.Lava.StartPulseClock, data.Lava.StartLavaClock) : null) { StageIndex = stageIndex };
        run.SetGround((c, r) => (ushort)bg1.EntryAt(c, r), stage.Layers[0].FirstRowRead, bg1.HeightInTiles,
            groundFile.Tiles.Select(b => (byte)b).ToArray(),
            (groundFile.Loads ?? []).ToDictionary(l => l.Argument, l => (l.FirstTile, l.Tiles.Select(b => (byte)b).ToArray())));
        run.Input.Carry((Pad)first.Word(0x0E70), (Pad)first.Word(0x0E72), first.Word(0x0E7C));
        run.Offsets.Load(first.Word(0x74), first.Word(0x76), first.Word(0x7A), first.Word(0x7C));
        run.SectionMode = run.Enemies.SectionMode = first.Word(0x0600);
        foreach (var (row, bytes) in first.Objects)
        {
            if (row is >= 1 and <= PlayerObjects.Count) run.Objects.Slots[row - 1].FromBytes(bytes);
            foreach (var pool in new[] { run.Enemies.PoolA, run.Enemies.PoolB })
                for (int s = 0; s < pool.Count; s++) if (RowIndex(pool, s) == row) pool.Slots[s].FromBytes(bytes);
        }
        if (first.Effects.Length > 0) run.Effects.FromBytes(first.Effects);
        run.EnemyTileFrame = first.Word(0x62);
        run.Score.Value = CapturedScore(first);
        run.Score.HiScore = CapturedHiScore(first);
        run.Score.NextExtend = CapturedExtend(first);
        run.HScroll.Load(first.Word(0x58) | (uint)first.Word(0x5A) << 16);
        return run;
    }

    private static string RepoRoot() => ShipCapture.RepoRoot();

    /// <summary>StageRun with the capture's button map, rapid-fire setting and game clock.</summary>
    public static StageRun NewRun(ShipCapture capture)
    {
        var (setup, records, _, tables, bg1, firstRowRead, ground, sprites) = Stage1Pack.Load();
        var s = capture.Settings;
        var map = new ButtonMap((Pad)s[5], (Pad)s[6], (Pad)s[7], (Pad)s[8]);
        var run = new StageRun(setup, records, tables, sprites, map, s[2], clock: (ushort)(capture.Steps[0].Word(0xD6) - 1),
            enemies: Stage1Pack.Enemies(), difficulty: s[3]) { StageIndex = s[1] };
        run.SetGround((c, r) => (ushort)bg1.EntryAt(c, r), firstRowRead, bg1.HeightInTiles, ground, Stage1Pack.GroundLoads());
        // the score carried into the stage (from the save state), as the first step logged it
        if (capture.Steps[0].HasStageRow)
        {
            run.EnemyTileFrame = capture.Steps[0].Word(0x62);   // the cycle runs on from before the stage
            run.Score.Value = CapturedScore(capture.Steps[0]);
            run.Score.HiScore = CapturedHiScore(capture.Steps[0]);
            run.Score.NextExtend = CapturedExtend(capture.Steps[0]);
        }
        return run;
    }

    /// <summary>Runs capture step <paramref name="i"/>.</summary>
    public void Step(int i)
    {
        _previous = i > 0 ? Capture.Steps[i - 1] : null;
        _current = Capture.Steps[i];
        _index = i;
        var ship = Run.Ship;
        if (Capture.HoldsLives) ship.Lives = 3;   // the capture script held them (log-stage.lua without AXELAY_LIVES=free)
        byte hitBefore = ship.Hit;
        _freeAtStart.Clear();
        foreach (var pool in new[] { Run.Enemies.PoolA, Run.Enemies.PoolB })
            for (int s = 0; s < pool.Count; s++)
                if (pool.Slots[s].IsFree) _freeAtStart.Add((pool == Run.Enemies.PoolA, s));
        for (int s = 0; s < Run.Enemies.PoolB.Count; s++) _kindAtStart[s] = Run.Enemies.PoolB.Slots[s].Kind;
        _standInsAtStepStart = StandIns;
        int adoptionsAtStart = Adoptions + BulletCollisionAdoptions + ParticleAdoptions + ScoreAdoptions;
        _standInInitRan = false;
        _scriptSlots.Clear();
        Run.Script.HoldWaitAt = HeldWait();
        Run.Step((Pad)_current.Word(0xF0));
        if (Run.Script.HoldWaitAt >= 0 && Run.Script.Next == Run.Script.HoldWaitAt + 1) WaitsHeld++;
        foreach (var (slot, type) in _scriptSlots)
        {
            ScriptObjects++;
            bool live = slot >= 0 && _current.Objects.TryGetValue(RowIndex(Run.Enemies.PoolB, slot), out var bytes) && (bytes[0] | bytes[1] << 8) == type;
            // no free record in the port: the original must not have made one either (no record of the type that was not one before)
            if (slot < 0) live = !Enumerable.Range(0, Run.Enemies.PoolB.Count).Any(k => _kindAtStart[k] != type
                && _current.Objects.TryGetValue(RowIndex(Run.Enemies.PoolB, k), out var o) && (o[0] | o[1] << 8) == type);
            if (!live && ScriptSlotMisses.Count < 15)
                ScriptSlotMisses.Add($"frame {_current.Frame}: script type ${type:X2} took pool-B slot {slot} in the port, the original has " +
                    (slot >= 0 && _current.Objects.TryGetValue(RowIndex(Run.Enemies.PoolB, slot), out var b) ? $"type ${b[0] | b[1] << 8:X2} there" : "nothing there") + $" (type there: slots {string.Join(' ', Enumerable.Range(0, Run.Enemies.PoolB.Count).Where(k => _current.Objects.TryGetValue(RowIndex(Run.Enemies.PoolB, k), out var o) && (o[0] | o[1] << 8) == type))}; free at start {string.Join(' ', _freeAtStart.Where(f => !f.PoolA).Select(f => f.Slot).Order())})");
        }
        BulletCollisionStandIns();
        if (hitBefore == 0 && ship.Hit != 0) ShipHits++;

        if (!Capture.SideView) AdoptParticles();
        // deaths in code not ported yet add score the port cannot know: taken from the capture on those steps only
        if (_current.HasStageRow)
        {
            uint score = CapturedScore(_current);
            if (Run.Score.Value != score && _enemyStandInRan)
            {
                ScoreAdoptions++;
                Run.Score.Value = score;
                Run.Score.HiScore = CapturedHiScore(_current);
                // a raised threshold is the extra life those points gave ($02:B970): the life and its HUD redraw
                if (CapturedExtend(_current) != Run.Score.NextExtend) { ship.Lives++; ship.DrawLives(); }
                Run.Score.NextExtend = CapturedExtend(_current);
            }
        }
        // (M7) the step's sound requests against the sound capture: code not ported (a stand-in, an adoption) may have pushed more
        Sounds?.Check(_current.Frame, Run.Sound.Requested, StandIns != _standInsAtStepStart || _standInInitRan || _enemyStandInRan ||
            Adoptions + BulletCollisionAdoptions + ParticleAdoptions + ScoreAdoptions != adoptionsAtStart);
        _enemyStandInRan = false;
    }

    // ---- enemy stand-ins (M4) ----

    /// <summary>Records of not-ported types set from the capture where their handler ran this step.</summary>
    public int StandIns { get; private set; }

    /// <summary>Stand-in runs by pool and type ("B76").</summary>
    public SortedDictionary<string, int> StandInTypes { get; } = [];

    /// <summary>Records the original created in code not ported yet, taken from the capture at the end of a step.</summary>
    public int Adoptions { get; private set; }

    /// <summary>(M7) The sound check against captures/pushes-*/ (null without a sound capture of the run).</summary>
    public StageSounds? Sounds { get; }

    /// <summary>The first adoptions (frame, slot, type), for the report.</summary>
    public List<string> AdoptionLog { get; } = [];

    /// <summary>Adoptions of a ported type in a step where no stand-in ran: ported code should have made the record (a death's
    /// explosion, a child), so the port is wrong there. Not counting <see cref="KnownAdoptions"/>.</summary>
    public List<string> UnexplainedAdoptions { get; } = [];

    /// <summary>Adoptions not explained yet (open, docs/milestone-4.md): a type $4C in pool B's slot 16 the original has and the port
    /// does not, three times in the first section (step from the fly-in, pool A?, slot, type): frames 662, 918, 1,091 of the stage and
    /// death captures, 4,094, 4,350, 4,522 after the death capture's continue (M4 step 11: the same steps of the stage).</summary>
    private static readonly HashSet<(int Step, bool PoolA, int Slot, int Type)> KnownAdoptions =
        [(604, false, 16, 0x4C), (860, false, 16, 0x4C), (1031, false, 16, 0x4C)];

    private int _index;

    private int _standInsAtStepStart;

    private bool _standInInitRan;

    /// <summary>Steps on which the score was taken from the capture (a not-ported enemy ran).</summary>
    public int ScoreAdoptions { get; private set; }

    /// <summary>Records taken over in the last step (before its collisions): (pool A?, slot). Compared from the next step on.</summary>
    public HashSet<(bool PoolA, int Slot)> Adopted { get; } = [];

    private bool _enemyStandInRan;

    /// <summary>Not-ported types only ported code creates (pool A?, type). Their records must appear where the port's code made them.
    /// The mid-boss's falling shots A $05, debris B $47 and missiles B $4D were the first (ported in M4 step 7b); since 8d the
    /// shots A $26 that type $8D fires (ported in 8e); since 9a the final boss's children B $89 (its body makes them; ported in 9d); since 9c its
    /// debris B $15 (ported in 9e). Empty again: kept for later bosses.</summary>
    private static readonly HashSet<(bool PoolA, int Type)> MadeByPortedCode = [];

    /// <summary>Records of not-ported types made by ported code in the wrong place or step (see <see cref="MadeByPortedCode"/>).</summary>
    public List<string> SpawnMisses { get; } = [];

    private readonly HashSet<(bool PoolA, int Slot)> _freeAtStart = [];

    /// <summary>The o-row index of a pool record ($1000 + 24 x index).</summary>
    public static int RowIndex(ObjectPool pool, int slot) => (pool.AddressOf(slot) - 0x1000) / 24;

    /// <summary>Types a record becomes in place (explosions, the shockwave): a stand-in may have turned into one.</summary>
    private static readonly HashSet<int> MadeInPlace = [0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0xA6, 0xBB, 0xBC];

    private void CopyFromCapture(ObjectPool pool, int slot)
    {
        var r = pool.Slots[slot];
        bool live = _current!.Objects.TryGetValue(RowIndex(pool, slot), out var bytes);
        if (live) r.FromBytes(bytes!);
        else
        {
            r.Free();
        }
    }

    // records the original has but the port does not (created by code not ported yet) are taken over; records of
    // not-ported types the original freed are freed
    /// <summary>Steps where the capture's reading stopped at a wait for loads ($0E) that the port, whose loads are always done, would
    /// have passed (<see cref="ScriptReader.HoldWaitAt"/>): taken from the capture (M6 step 9, beyond hard).</summary>
    public int WaitsHeld { get; private set; }

    private int _scriptBase = -1;

    // the record index of a wait the capture's reading stopped after this step ($6C points just past it) that the port has not passed yet
    private int HeldWait()
    {
        if (!_current!.HasStageRow) return -1;
        if (_scriptBase < 0) _scriptBase = ScriptBase(Capture);
        int k = (_current.Word(0x6C) - _scriptBase) / 5 - 1;
        var records = Run.Script.Records;
        return k >= 0 && k < records.Count && k >= Run.Script.Next && records[k].IsCommand && records[k].Type == ScriptReader.WaitCommand ? k : -1;
    }

    /// <summary>The address ($1C bank offset) of the capture's stage's first script record, from the base pack.</summary>
    public static int ScriptBase(ShipCapture capture)
    {
        string name = capture.Six ? "stage6" : capture.Water ? "stage4" : capture.SideView ? "stage2" : capture.Lava ? "stage5" : capture.TopViewSetup ? "stage3" : "stage1";
        var pack = Pack.Load(ShipCapture.BasePackRoot());
        var first = pack.ReadJson<ScriptFile>($"stages/{name}/{pack.Stage(name).Script}").Records[0];
        return Convert.ToInt32(first.Address[4..], 16);
    }

    /// <summary>Steps where a life an extend gave was held back to 3 before the rank step (see <see cref="AdoptEnemies"/>).</summary>
    public int ExtendsHeldBack { get; private set; }

    private void AdoptEnemies()
    {
        // log-stage.lua holds the lives at 3 at each frame's end: in a step that takes two frames that write lands inside the step,
        // after the enemy loop's extend and before the rank step (easy capture, frame 16,682: the rank kept lives 3), so the port's
        // life from an extend in such a step is held back here, where the capture's was (a capture aid, M6 step 9)
        if (Capture.HoldsLives && Run.Ship.Lives > 3 && _previous != null && _current!.Frame - _previous.Frame == 2)
        {
            Run.Ship.Lives = 3;
            ExtendsHeldBack++;
        }
        Adopted.Clear();
        HashSet<int> links = Capture.Six ? Run.Types6!.LinkSlots() : [];
        foreach (var pool in new[] { Run.Enemies.PoolA, Run.Enemies.PoolB })
            for (int s = 0; s < pool.Count; s++)
            {
                var r = pool.Slots[s];
                bool live = _current!.Objects.TryGetValue(RowIndex(pool, s), out var bytes);
                // stage 6: type $01 records are ported only as the links of a beam $22 (other code, the machine group's, makes its own: step 12ak)
                bool portedThere = Run.Enemies.IsPorted(pool, r.Kind, r.A >> 8) && !(Capture.Six && pool == Run.Enemies.PoolB && r.Kind == Axelay.Core.Enemies.Stage6Types.Link && !links.Contains(s));
                if (r.IsFree && live || !r.IsFree && !portedThere)
                {
                    bool poolA = pool == Run.Enemies.PoolA;
                    if (live)
                    {
                        // a record of a type only ported code makes, missing in the port: that code did not make it (or not there)
                        int kind = bytes![0] | bytes[1] << 8;
                        if (r.IsFree && MadeByPortedCode.Contains((poolA, kind)) && SpawnMisses.Count < 15)
                            SpawnMisses.Add($"frame {_current.Frame}: {(poolA ? "A" : "B")}{s} type ${kind:X2} made in the original, not in the port");
                        if (Run.Enemies.IsPorted(pool, kind, bytes[0x0F]) && StandIns == _standInsAtStepStart && !_standInInitRan && !KnownAdoptions.Contains((_index, poolA, s, kind)))
                            UnexplainedAdoptions.Add($"frame {_current.Frame}: {(poolA ? "A" : "B")}{s} type ${kind:X2} in the original, not made by the port (no stand-in ran)");
                        if (AdoptionLog.Count < 40)
                            AdoptionLog.Add($"frame {_current.Frame}: {(poolA ? "A" : "B")}{s} type ${kind:X2}{(r.IsFree ? "" : $" over type ${r.Kind:X2}")}");
                        r.FromBytes(bytes);
                        Adopted.Add((poolA, s));
                        Adoptions++;
                        _unportedSinceRandomCheck = true;
                    }
                    else
                    {
                        // a record of a not-ported type the original does not have: ported code made it where the original did not
                        if (SpawnMisses.Count < 15)
                            SpawnMisses.Add($"frame {_current.Frame}: {(poolA ? "A" : "B")}{s} type ${r.Kind:X2} made in the port, not in the original");
                        r.Free();
                    }
                }
            }
    }

    /// <summary>Collision results taken from the capture because a bullet of a not-ported type caused them (see below).</summary>
    public int BulletCollisionAdoptions { get; private set; }

    // A bullet that hits the ship, or is shot down, is freed by the collision in the same step, so a stand-in bullet (set from
    // the capture's end of the step) is already gone when the port's collision runs. Until the bullet types are ported (step
    // 6), what such a bullet did is taken from the capture: the ship's hit 1 and knock-back, a shot's hit 1, the ring's sparks.
    private void BulletCollisionStandIns()
    {
        if (!Run.Enemies.PoolA.Slots.Any(r => !r.IsFree && !Run.Enemies.IsPorted(Run.Enemies.PoolA, r.Kind)) &&
            !(_previous?.Objects.Any(o => o.Key is >= 29 and < 61) ?? false))
            return;
        var ship = Run.Ship;
        if (_current!.Byte(0x1005) == 1 && (ship.Hit, ship.Vx, ship.Vy) != (1, _current.Word(0x100A), _current.Word(0x100C)))
        {
            ship.Hit = 1;
            ship.Vx = _current.Word(0x100A);
            ship.Vy = _current.Word(0x100C);
            BulletCollisionAdoptions++;
        }
        for (int s = 0; s < PlayerObjects.Count; s++)
        {
            var r = Run.Objects.Slots[s];
            if (!r.IsFree && r.Hit == 0 && _current.Objects.TryGetValue(s + 1, out var original) && original[5] == 1)
            {
                r.Hit = 1;
                BulletCollisionAdoptions++;
            }
        }
    }

    /// <summary>Particles taken from the capture: those made this step by code not ported yet.</summary>
    public int ParticleAdoptions { get; private set; }

    /// <summary>Timers a particle has at the end of the step that made it, by its maker (the ring of a shot-down bullet, $00:C764,
    /// $10, is ported since step 4): the aimed particle of the bosses ($00:C65C, $20), counted down once before the
    /// step ends. The spread shot's spray ($00:C636, 8 -> 7) is ported and compared.</summary>
    private static readonly HashSet<ushort> NotPortedNewTimers = [0x0F];

    private void AdoptParticles()
    {
        if (_current!.Effects.Length < 250) return;
        var original = Run.Effects.ToBytes();
        var captured = _current.Effects.AsSpan(0, 250).ToArray();
        bool changed = false;
        for (int i = 0; i < EffectList.Count; i++)
        {
            ushort timer = (ushort)(captured[i * 10] | captured[i * 10 + 1] << 8);
            if (!NotPortedNewTimers.Contains(timer) || original.AsSpan(i * 10, 10).SequenceEqual(captured.AsSpan(i * 10, 10))) continue;
            captured.AsSpan(i * 10, 10).CopyTo(original.AsSpan(i * 10));
            changed = true;
            ParticleAdoptions++;
        }
        if (changed) Run.Effects.FromBytes(original);
    }

    public static uint CapturedScore(ShipStep s) => s.Word(0x0300) | (uint)s.Byte(0x0302) << 16;
    public static uint CapturedHiScore(ShipStep s) => s.Word(0x1E4C) | (uint)s.Byte(0x1E4E) << 16;
    public static uint CapturedExtend(ShipStep s) => s.Word(0x0304) | (uint)s.Byte(0x0306) << 16;
}

/// <summary>The captures the replay tests run on: "ship" (newest captures/ship-*, M3) and "stage" (stage 1 of the newest
/// captures/stage-*, M4). Null with a reason when the capture is missing (the test skips).</summary>
public static class ReplayCaptures
{
    /// <summary>How far the M3 replays follow the stage capture: through the mid-boss's destruction and the scroll restart (M4
    /// step 7) into the second section, whose types are stand-ins until step 8, up to <see cref="StandInsSuffice"/>; the
    /// final boss takes the section at frame 11,671 ($0600 = $3A, step 9; its body since 9a). The replays grow with the port.</summary>
    public static ShipCapture? StageUntilPorted()
    {
        var all = ShipCapture.Stage1();
        if (all == null) return null;
        int until = StandInsSuffice;
        return all with { Steps = all.Steps.Where(s => s.Frame < until).ToList(), Writes = all.Writes.Where(w => w.Frame < until).ToList() };
    }

    /// <summary>The first frame the replays cannot follow (they run to the frame before): after the stage clear (frame 16,799: $0326 = 2
    /// and the mode changes to $0B, where the run ends, M4 step 11; the stage capture's stage 1 ends there). No stand-ins are left on stage 1 (M4 step 9e). Was 8,755 until $8C was ported (8f-a), 10,377 until the BG1 map took in the rows
    /// $7E:7000-$77FF the original reads before the final boss (8f-b; docs/enemy-findings.md section 10, "Past the map's top",
    /// "The ship hit at 10,511"), 11,671 until the body was ported (9a; section 11, "The body ported"), 16,173 until the destruction and the stage end were ported
    /// (9e; section 11, "The destruction and the stage clear ported").</summary>
    public const int StandInsSuffice = 16800;

    /// <summary>The death capture from stage 1's start through the step that ends in game over (its row already shows mode 7:
    /// $00:A33E switches the mode inside the step), lives not held (M4 step 11).</summary>
    public static ShipCapture? DeathUntilGameOver()
    {
        var all = ShipCapture.Death();
        if (all == null) return null;
        int over = all.Steps.ToList().FindIndex(s => s.Word(0x32) == 7);
        return all.Part(0, over < 0 ? all.Steps.Count : over + 1);
    }

    private static ShipCapture? _continued;

    /// <summary>The game after the death capture's continue: <see cref="GameProgress"/> takes the first part's game over and the
    /// continue ($00:DB44), and the stage runs again from its fly-in (mode 5 sub-state 1; the screens between, continue countdown,
    /// weapon select and stage setup, are M6's: the clock and the enemy tile cycle are taken from the capture there) through
    /// the second game over. The loadout is the default one, which the capture's weapon select gave back.</summary>
    public static ShipCapture? DeathAfterContinue()
    {
        if (_continued != null) return _continued;
        var all = ShipCapture.Death();
        var first = DeathUntilGameOver();
        if (all == null || first == null) return null;
        var replay = new ShipReplay(first);
        for (int i = 0; i < first.Steps.Count; i++) replay.Step(i);
        var progress = new GameProgress(continues: 5);   // the save state's $1E60 (the w rows show 4 after the first game over)
        progress.GameOver(replay.Run);
        progress.Continue();
        _progress = progress;
        var steps = all.Steps.ToList();
        // the first row showing the fly-in is the setup's last step (it moves the sub-state on); the fly-in runs from the next one,
        // where the save state the port's stage start was taken from also is
        int start = steps.FindIndex(first.Steps.Count, s => s.Word(0x32) == 5 && s.Word(0x34) == 1) + 1;
        var before = steps[start - 1];
        int over = steps.FindIndex(start, s => s.Word(0x32) == 7);
        return _continued = all.Part(start, over < 0 ? steps.Count : over + 1) with
        {
            Prepare = run =>
            {
                progress.Start(run);
                run.Input.Carry((Pad)before.Word(0x0E70), (Pad)before.Word(0x0E72));
            },
        };
    }

    /// <summary>A copy of the game state <see cref="DeathAfterContinue"/> starts from (after the first game over and the continue).</summary>
    public static GameProgress? Progress => _progress?.Copy();

    private static GameProgress? _progress;

    public static (ShipCapture? Capture, string Reason) Get(string which)
    {
        if (which == "stage") return (StageUntilPorted(), "no captures/stage-*/stage-0.csv");
        if (which == "death") return (DeathUntilGameOver(), "no captures/death-*/stage-0.csv");
        if (which == "continue") return (DeathAfterContinue(), "no captures/death-*/stage-0.csv");
        if (which is "easy1" or "hard1" or "beyond1") return (ShipCapture.Level(which[..^1], 1), $"no captures/level-*/{which[..^1]} through stage 1's clear");
        var path = ShipCapture.FindFile();
        return (path == null ? null : ShipCapture.Load(path), "no captures/ship-*/ship-*.csv");
    }
}
