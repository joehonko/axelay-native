// Axelay native host (M2; stage 2 and the side view M5). Never reads the ROM.
// Usage: dotnet Axelay.Game.dll [pack folder]
//        dotnet Axelay.Game.dll [pack folder] --shot <log-scroll csv> <frame> <out.png> [lag]
//        dotnet Axelay.Game.dll [pack folder] --shot-ship <log-ship csv> <frame> <out.png> [lag] [nosprites] [port]
//        dotnet Axelay.Game.dll [pack folder] [--stage 2] (a new game, F5 and --play start at that stage)
//        dotnet Axelay.Game.dll [pack folder] --boss (stage 2 from its boss: a new game and F5 run ahead to it, lives held)
//        dotnet Axelay.Game.dll [pack folder] --ending [0-3] (M6 step 8: the ending at once, at that level)
//        any of these with --mute: no sound (M7 step 4; AXELAY_WAV=<file.wav> writes what the sound chip played)
//        any of these with --dev: the developer keys P, N, F5, F2, F12 work (M9 step 7)
//        dotnet Axelay.Game.dll [pack folder] --play <steps> <out.png> (any picture check: --native <w>x<h>)
//        dotnet Axelay.Game.dll [pack folder] --shot-stage2 <captures/stage2-* folder> <frame> <out.png> [nosprites]
//        dotnet Axelay.Game.dll [pack folder] --shot-stage4 <captures/stage4-* folder> <frame> <out.png> [nosprites]
//        dotnet Axelay.Game.dll [pack folder] --shot-stage5 <captures/stage5-* folder> <frame> <out.png> [nosprites]
//        dotnet Axelay.Game.dll [pack folder] --shot-weapon <stage> <clock hex> <out.png> [pads...] (M6 step 4)
//        dotnet Axelay.Game.dll [pack folder] --shot-stage6 <captures/stage6-* folder> <frame> <out.png> [nosprites]
//        (AXELAY_SPRITES=1 also prints the sprites and the sprite definitions the pack lacks)
// The pack defaults to assets/base of the repository (found from the program's folder upwards).
// --shot (picture check, M2 step 6): renders the reference picture for a frame of a tools/mesen/log-scroll.lua capture and
// exits. The tables use the positions of the "s" row <lag> rows earlier (default 2: the tables are built before the advance,
// and the screenshot shows the picture drawn during the frame before; best match in docs/milestone-2.md, step 6 results);
// horizontal scrolls are the row's own; brightness 11.
// --shot-ship (picture check, M3 step 7): renders the reference picture for the Mesen screenshot of frame F of a
// tools/mesen/log-ship.lua capture (alignment: see ShotFromShipCapture); nosprites leaves the sprites out; port draws the
// port's own sprites, scrolls and enemy tile cycle instead of the capture's (what the game window would show).
using Axelay.Assets.Pack;
using Axelay.Core.Stage;
using Axelay.Game;

// M12: draw at the monitor's real resolution under Windows display scaling (before any window exists)
var dpi = DpiAwareness.Enable();
if (dpi != "per-monitor") Console.WriteLine($"display scaling awareness: {dpi}");

var rest = args.ToList();
// --mute (M7 step 4): no sound (the picture checks never play it)
bool mute = rest.Remove("--mute");
// --dev (M9 step 7): the developer keys P (freeze), N (one step while frozen), F5 (restart), F2 and F12 work
bool dev = rest.Remove("--dev");
// --rom <file> (M10 step 1): build the asset pack from this ROM into %AppData%/Axelay/pack (replacing a pack there), then play
string? romArg = null;
int romAt = rest.IndexOf("--rom");
if (romAt >= 0 && romAt + 1 < rest.Count) { romArg = rest[romAt + 1]; rest.RemoveRange(romAt, 2); }
int bootAt = rest.IndexOf("--spc-boot");
if (bootAt >= 0 && bootAt + 1 < rest.Count) { Environment.SetEnvironmentVariable(Axelay.Convert.BootRomFile.EnvironmentVariable, rest[bootAt + 1]); rest.RemoveRange(bootAt, 2); }
// --native <w>x<h>: any picture check saves the native picture at that size instead of the 256x224 reference
(int, int)? nativeSize = null;
int nativeAt = rest.IndexOf("--native");
if (nativeAt >= 0 && nativeAt + 1 < rest.Count)
{
    var size = rest[nativeAt + 1].Split('x');
    nativeSize = (int.Parse(size[0]), int.Parse(size[1]));
    rest.RemoveRange(nativeAt, 2);
}
// --shot-weapon <stage 1-6> <clock> <out.png> [pads...] (M6 step 4): the weapon select after one step per pad (- none, or Pad names
// joined by +, e.g. A, Right, Start), the last at clock <clock> ($D6, hex), at brightness 11; written on the CPU, no window.
List<string>? weaponShot = null;
int weaponShotAt = rest.IndexOf("--shot-weapon");
if (weaponShotAt >= 0)
{
    weaponShot = rest.Skip(weaponShotAt + 1).ToList();
    rest = rest.Take(weaponShotAt).ToList();
    if (weaponShot.Count < 3) { Console.Error.WriteLine("--shot-weapon needs <stage> <clock> <out.png> [pads...]"); return 1; }
}
// --shot-flow <flow.csv> <frame> <out.png> (M6 step 5): the title or the set-up screen at <frame> of a log-flow.lua run (step-5 s rows); CPU, no window.
// Also the logo, the intro (step 7) and the ending (step 8: captures/ending-20261117/<run>/flow.csv, from stage 6's clear).
List<string>? flowShot = null;
int flowShotAt = rest.IndexOf("--shot-flow");
if (flowShotAt >= 0)
{
    flowShot = rest.Skip(flowShotAt + 1).ToList();
    rest = rest.Take(flowShotAt).ToList();
    if (flowShot.Count < 3) { Console.Error.WriteLine("--shot-flow needs <flow.csv> <frame> <out.png>"); return 1; }
}
// --shot-continue <flow.csv> <frame> <score hex> <hi score hex> <out.png> (M6 step 4): the continue screen of a log-flow.lua run
List<string>? continueShot = null;
int continueShotAt = rest.IndexOf("--shot-continue");
if (continueShotAt >= 0)
{
    continueShot = rest.Skip(continueShotAt + 1).ToList();
    rest = rest.Take(continueShotAt).ToList();
    if (continueShot.Count < 5) { Console.Error.WriteLine("--shot-continue needs <flow.csv> <frame> <score> <hi score> <out.png>"); return 1; }
}
List<string>? shipShot = null;
int shipShotAt = rest.IndexOf("--shot-ship");
if (shipShotAt >= 0)
{
    shipShot = rest.Skip(shipShotAt + 1).ToList();
    rest = rest.Take(shipShotAt).ToList();
    if (shipShot.Count < 3)
    {
        Console.Error.WriteLine("--shot-ship needs <log-ship csv> <frame> <out.png>");
        return 1;
    }
}
// --stage <n>: a new game (and F5) starts at stage n (1 to 6) instead of stage 1, with the default loadout
string startStage = "stage1";
int stageAt = rest.IndexOf("--stage");
if (stageAt >= 0 && stageAt + 1 < rest.Count)
{
    if (!int.TryParse(rest[stageAt + 1], out int sn) || sn is < 1 or > 6)
    {
        Console.Error.WriteLine("--stage needs a stage number from 1 to 6");
        return 1;
    }
    startStage = $"stage{sn}";
    rest.RemoveRange(stageAt, 2);
}
// --ending [level 0-3] (M6 step 8): practice aid, start at stage 6's clear, so the ending plays at once (level: 0 easy, 1 normal (default),
// 2 hard, 3 beyond hard; the next loop then goes on one level up)
int endingAt = rest.IndexOf("--ending");
int? endingLevel = null;
if (endingAt >= 0)
{
    endingLevel = endingAt + 1 < rest.Count && int.TryParse(rest[endingAt + 1], out int lv) && lv is >= 0 and <= 3 ? lv : 1;
    if (endingAt + 1 < rest.Count && int.TryParse(rest[endingAt + 1], out _)) rest.RemoveAt(endingAt + 1);
    rest.RemoveAt(endingAt);
}
// --level <0-3> (M6 step 9): practice aid, play at that level (0 easy, 1 normal, 2 hard, 3 beyond hard: the level a hard clear
// unlocks, here without clearing hard first); LEVEL and the continues as the set-up screen sets them (GameFlow.SetPracticeLevel)
int levelAt = rest.IndexOf("--level");
int? practiceLevel = null;
if (levelAt >= 0)
{
    if (levelAt + 1 >= rest.Count || !int.TryParse(rest[levelAt + 1], out int pl) || pl is < 0 or > 3)
    {
        Console.Error.WriteLine("--level needs 0 (easy), 1 (normal), 2 (hard) or 3 (beyond hard)");
        return 1;
    }
    practiceLevel = pl;
    rest.RemoveRange(levelAt, 2);
}
// --mode classic|new (M9 step 1, decision 0006): the game mode for this run (not saved); the F6 hotkey and settings.json choose otherwise
Axelay.Core.Flow.GameMode? modeOverride = null;
int modeAt = rest.IndexOf("--mode");
if (modeAt >= 0)
{
    if (modeAt + 1 >= rest.Count || !Enum.TryParse<Axelay.Core.Flow.GameMode>(rest[modeAt + 1], true, out var gm) || !Enum.IsDefined(gm))
    {
        Console.Error.WriteLine("--mode needs classic or new");
        return 1;
    }
    modeOverride = gm;
    rest.RemoveRange(modeAt, 2);
}
// --shot-ending <steps> <out.png> with --ending: the ending's picture after that many steps, started as --ending starts it (CPU, no window)
List<string>? endingShot = null;
int endingShotAt = rest.IndexOf("--shot-ending");
if (endingShotAt >= 0)
{
    endingShot = rest.Skip(endingShotAt + 1).Take(2).ToList();
    if (endingShot.Count < 2) { Console.Error.WriteLine("--shot-ending needs <steps> <out.png>"); return 1; }
    rest.RemoveRange(endingShotAt, 3);
}
// --boss: start at stage 2 (or the --stage given) and run ahead to its boss (F5 too; StageSession.SkipToBoss)
bool toBoss = rest.Remove("--boss");
// --skip <steps>: practice aid, a new game runs ahead that many steps without buttons (lives held) and plays from there (StageSession.SkipSteps)
int skipSteps = 0;
int skipAt = rest.IndexOf("--skip");
if (skipAt >= 0 && skipAt + 1 < rest.Count && int.TryParse(rest[skipAt + 1], out int skipN) && skipN > 0) { skipSteps = skipN; rest.RemoveRange(skipAt, 2); }
if (toBoss && startStage == "stage1") startStage = "stage2";
// --lives <n|inf>: practice aid, a new game and a continue start with n lives (1-99; more lives raise the rank), or inf:
// the lives are held at 3 and never run out (StageSession.HoldLives)
int? lives = null;
bool holdLives = false;
int livesAt = rest.IndexOf("--lives");
if (livesAt >= 0 && livesAt + 1 < rest.Count)
{
    string value = rest[livesAt + 1];
    if (value is "inf" or "infinite") holdLives = true;
    else if (int.TryParse(value, out int n) && n is >= 1 and <= 99) lives = n;
    else
    {
        Console.Error.WriteLine("--lives needs a number from 1 to 99, or inf");
        return 1;
    }
    rest.RemoveRange(livesAt, 2);
}
List<string>? stage2Shot = null;
int stage2ShotAt = rest.IndexOf("--shot-stage2");
if (stage2ShotAt >= 0)
{
    stage2Shot = rest.Skip(stage2ShotAt + 1).ToList();
    rest = rest.Take(stage2ShotAt).ToList();
    if (stage2Shot.Count < 3)
    {
        Console.Error.WriteLine("--shot-stage2 needs <capture folder> <frame> <out.png>");
        return 1;
    }
    startStage = "stage2";
}
List<string>? stage3Shot = null;
int stage3ShotAt = rest.IndexOf("--shot-stage3");
if (stage3ShotAt >= 0)
{
    stage3Shot = rest.Skip(stage3ShotAt + 1).ToList();
    rest = rest.Take(stage3ShotAt).ToList();
    if (stage3Shot.Count < 3)
    {
        Console.Error.WriteLine("--shot-stage3 needs <capture folder> <frame> <out.png>");
        return 1;
    }
    startStage = "stage3";
}
List<string>? stage4Shot = null;
int stage4ShotAt = rest.IndexOf("--shot-stage4");
if (stage4ShotAt >= 0)
{
    stage4Shot = rest.Skip(stage4ShotAt + 1).ToList();
    rest = rest.Take(stage4ShotAt).ToList();
    if (stage4Shot.Count < 3)
    {
        Console.Error.WriteLine("--shot-stage4 needs <capture folder> <frame> <out.png>");
        return 1;
    }
    startStage = "stage4";
}
List<string>? stage5Shot = null;
int stage5ShotAt = rest.IndexOf("--shot-stage5");
if (stage5ShotAt >= 0)
{
    stage5Shot = rest.Skip(stage5ShotAt + 1).ToList();
    rest = rest.Take(stage5ShotAt).ToList();
    if (stage5Shot.Count < 3)
    {
        Console.Error.WriteLine("--shot-stage5 needs <capture folder> <frame> <out.png>");
        return 1;
    }
    startStage = "stage5";
}
List<string>? stage6Shot = null;
int stage6ShotAt = rest.IndexOf("--shot-stage6");
if (stage6ShotAt >= 0)
{
    stage6Shot = rest.Skip(stage6ShotAt + 1).ToList();
    rest = rest.Take(stage6ShotAt).ToList();
    if (stage6Shot.Count < 3)
    {
        Console.Error.WriteLine("--shot-stage6 needs <capture folder> <frame> <out.png>");
        return 1;
    }
    startStage = "stage6";
}
List<string>? play = null;
int playAt = rest.IndexOf("--play");
if (playAt >= 0)
{
    play = rest.Skip(playAt + 1).ToList();
    rest = rest.Take(playAt).ToList();
    if (play.Count < 2)
    {
        Console.Error.WriteLine("--play needs <steps> <out.png>");
        return 1;
    }
}
ShotRequest? shot = null;
int shotAt = rest.IndexOf("--shot");
if (shotAt >= 0)
{
    var shotArgs = rest.Skip(shotAt + 1).ToList();
    rest = rest.Take(shotAt).ToList();
    if (shotArgs.Count < 3)
    {
        Console.Error.WriteLine("--shot needs <log-scroll csv> <frame> <out.png> [lag]");
        return 1;
    }
    shot = ShotFromCapture(shotArgs[0], int.Parse(shotArgs[1]), shotArgs[2], shotArgs.Count > 3 ? int.Parse(shotArgs[3]) : 2);
}

bool anyShot = stage2Shot != null || stage3Shot != null || stage4Shot != null || stage5Shot != null || stage6Shot != null || play != null;
// a plain run (no picture check) can set up its pack in the game window (M17 step 2)
bool plainRun = !anyShot && shot == null && shipShot == null && endingShot == null && continueShot == null && flowShot == null && weaponShot == null;
string? packDir = null;
FirstRunSetup? firstRun = null;
try { (packDir, firstRun) = ResolvePack(rest.Count > 0 ? rest[0] : null, romArg, plainRun); }
catch (Axelay.Convert.PackSetupException e) { Console.Error.WriteLine(e.Message); return 1; }
catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
{
    // a damaged pack, or a pack folder that cannot be written or replaced (M14): a message, not a stack trace
    Console.Error.WriteLine($"The asset pack could not be read or set up: {e.Message}");
    return 1;
}
if (endingShot != null && packDir != null)
{
    MenuShots.EndingSteps(Pack.Load(packDir), endingLevel ?? 1, int.Parse(endingShot[0]), endingShot[1]);
    return 0;
}
if (firstRun != null) return RunSetup(firstRun);
if (packDir == null || !File.Exists(Path.Combine(packDir, "manifest.json")))
{
    Console.Error.WriteLine("No pack found. Usage: Axelay.Game [pack folder] [--rom <Axelay (USA).sfc>]");
    return 1;
}
if (continueShot != null)
{
    MenuShots.Continue(Pack.Load(packDir), continueShot[0], int.Parse(continueShot[1]), System.Convert.ToUInt32(continueShot[2], 16),
        System.Convert.ToUInt32(continueShot[3], 16), continueShot[4]);
    return 0;
}
if (flowShot != null)
{
    MenuShots.Flow(Pack.Load(packDir), flowShot[0], int.Parse(flowShot[1]), flowShot[2]);
    return 0;
}
if (weaponShot != null)
{
    MenuShots.Weapon(Pack.Load(packDir), int.Parse(weaponShot[0]) - 1, System.Convert.ToUInt16(weaponShot[1], 16), weaponShot[2], weaponShot.Skip(3));
    return 0;
}
StageSession session;
try { session = MakeSession(packDir); }
catch (Exception e) when (Axelay.Convert.PackSetup.IsPackFault(e, packDir))
{
    // a pack that is found but damaged or incomplete: the window offers to build the player's own again; else a message, not a stack trace
    Console.Error.WriteLine($"The asset pack in {packDir} is damaged: {e.Message}");
    if (plainRun && IsUserPack(packDir)) return RunSetup(NewSetup(RomSearch.DefaultFolders(), e.Message));
    Console.Error.WriteLine("To build a new one from your ROM, run the game once with --rom <Axelay (USA).sfc>.");
    return 1;
}
if (stage2Shot != null)
    shot = ShotFromStage2Capture(session, stage2Shot[0], int.Parse(stage2Shot[1]), stage2Shot[2], stage2Shot.Contains("nosprites"));
if (stage3Shot != null)
    shot = ShotFromStage2Capture(session, stage3Shot[0], int.Parse(stage3Shot[1]), stage3Shot[2], stage3Shot.Contains("nosprites"), "stage3", 16);
if (stage4Shot != null)
    shot = ShotFromStage2Capture(session, stage4Shot[0], int.Parse(stage4Shot[1]), stage4Shot[2], stage4Shot.Contains("nosprites"), "stage4", 23);
if (stage5Shot != null)
    shot = ShotFromStage2Capture(session, stage5Shot[0], int.Parse(stage5Shot[1]), stage5Shot[2], stage5Shot.Contains("nosprites"), "stage5", 33);
if (stage6Shot != null)
    shot = ShotFromStage2Capture(session, stage6Shot[0], int.Parse(stage6Shot[1]), stage6Shot[2], stage6Shot.Contains("nosprites"), "stage6", 39);
if (play != null)
    shot = ShotFromPlay(session, int.Parse(play[0]), play[1]);
if (shipShot != null)
    shot = ShotFromShipCapture(session, shipShot[0], int.Parse(shipShot[1]), shipShot[2], shipShot.Contains("nosprites"),
        shipShot.Contains("port"),
        shipShot.Skip(3).Where(a => int.TryParse(a, out _)).Select(int.Parse).DefaultIfEmpty(3).First());
if (shot != null && nativeSize != null) shot = shot with { NativeSize = nativeSize };
using var game = new GameHost(session, shot, mute) { ModeOverride = modeOverride, Dev = dev };
game.Run();
return 0;

// the first-run (or damaged pack) screen, then the game from the new pack
int RunSetup(FirstRunSetup setup)
{
    using var setupGame = new GameHost(setup, () => MakeSession(Axelay.Convert.PackSetup.DefaultUserPackDir), mute) { ModeOverride = modeOverride, Dev = dev };
    setupGame.Run();
    return 0;
}

// the game session from the pack and the command line's choices (also made by the window after a first-run build, M17 step 2)
StageSession MakeSession(string dir)
{
    var made = new StageSession(Pack.Load(dir), startStage, toBoss && stage2Shot == null && stage4Shot == null && stage6Shot == null, lives, holdLives,
        powerOn: stageAt < 0 && !toBoss && skipSteps == 0 && !anyShot && endingLevel == null, skipSteps: skipSteps);   // M6 step 5: the game starts at the Konami logo
    if (practiceLevel is { } level)
    {
        made.Flow.SetPracticeLevel(level);
        if (stageAt >= 0 || toBoss || skipSteps > 0) made.Restart();   // the run the session started already took the old level
    }
    if (endingLevel is { } el)
    {
        made.Flow.Options.Level = Math.Min(el, 2);
        made.Flow.StartAtEnding();
        made.Flow.Difficulty = el;
    }
    return made;
}

static string? FindBasePack()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
    {
        var candidate = Path.Combine(dir.FullName, "assets", "base");
        if (File.Exists(Path.Combine(candidate, "manifest.json"))) return candidate;
    }
    return null;
}

// --play: the game's own run (as the window plays it) for <steps> steps with fire held and no movement, Start tapped on the
// screens between the stages (the game flow); prints what happened and renders the last picture
static ShotRequest ShotFromPlay(StageSession session, int steps, string output)
{
    var modes = new List<string>();
    for (int i = 0; i < steps; i++)
    {
        var mode = (session.Flow.Mode, session.Flow.Sub);
        session.Step(Axelay.Core.Player.Pad.B | (!session.Flow.InPlay && i % 2 == 0 ? Axelay.Core.Player.Pad.Start : 0));
        var now = (session.Flow.Mode, session.Flow.Sub);
        if (now.Mode != mode.Mode || i == 0) modes.Add($"step {i + 1}: {now.Mode} {now.Sub}");
    }
    var run = session.Run;
    Console.WriteLine($"{string.Join("; ", modes)}; phase {run.Scroll.Phase} BG1 {run.Scroll.Bg1.Travelled}; lives {run.Ship.Lives}, score {run.Score.Value:X}, continues " +
        $"{session.Progress.Continues}, enemies A {run.Enemies.PoolA.Slots.Count(r => !r.IsFree)} B {run.Enemies.PoolB.Slots.Count(r => !r.IsFree)}");
    return new ShotRequest(session.View(), output);
}

// --shot-stage3 <capture folder> <frame> <out.png> [nosprites]: the same for stage 3 (M5 step 12c; capture segments from 16; the sideways
// scroll registers are taken from the capture because the ship is driven by its pads only; all object records are set from the o rows
// after every step, so the picture shows the capture's objects: the run starts without the setup's leftovers and would drift, and the
// logic is checked by the replays, not here)
// --shot-stage2 (picture check, M5 step 9d): the game's own stage 2 run started from a captures/stage2-* folder's setup step as the
// game starts it after stage 1 (StageSession.StartStage: loadout, clock, random state, pad, tile cycle, ship leftovers from the
// capture; objects and effects empty), driven by the capture's pads with the random state from the k rows and the score from the
// e rows (as the replays), lives held at 3; renders the picture after the step logged at frame - 1 (the stars of that step, the
// layers two steps older: StageSession.View). l row columns: 2 $32, 6 $D6, 7 $F0, 9-11 $0E70 $0E72 $0E7C, 16 $081E, 23 $1000-$1017,
// 24 $0322-$032B, 25 $0330-$0339, 28 $56; e row: 2 $0300-$0307, 3 $1E4C-$1E4F, 7 $62, 18 $080C.
static ShotRequest ShotFromStage2Capture(StageSession session, string folder, int frame, string output, bool noSprites,
    string stage = "stage2", int firstSegment = 6)
{
    Console.WriteLine("shot: reading the capture");
    var files = Enumerable.Range(firstSegment, stage == "stage3" ? 8 : stage == "stage4" ? 9 : 100).Select(k => Path.Combine(folder, $"stage-{k}.csv")).TakeWhile(File.Exists).ToList();
    if (stage == "stage5")   // segment 32 is the newest captures/stage4-* folder's (its first step, 82,517, is the first after the setup)
        files.Insert(0, Path.Combine(Directory.GetDirectories(Path.GetDirectoryName(Path.GetFullPath(folder))!, "stage4-*").Where(d => File.Exists(Path.Combine(d, "stage-32.csv"))).OrderBy(d => d).Last(), "stage-32.csv"));
    if (stage == "stage6")   // segment 38 (stage 6's setup at 98,105) is the newest captures/stage5-* folder's
        files.Insert(0, Path.Combine(Directory.GetDirectories(Path.GetDirectoryName(Path.GetFullPath(folder))!, "stage5-*").Where(d => File.Exists(Path.Combine(d, "stage-38.csv"))).OrderBy(d => d).Last(), "stage-38.csv"));
    var lines = files.SelectMany(File.ReadLines).Select(l => l.Split(',')).ToList();
    var steps = new List<(string[] L, string[]? E, (ushort AtShip, ushort AtObjects)? K, string? O)>();
    (ushort, ushort)? pending = null;
    foreach (var r in lines)
        if (r[0] == "k") pending = (System.Convert.ToUInt16(r[2], 16), System.Convert.ToUInt16(r[3], 16));
        else if (r[0] == "l") { steps.Add((r, null, pending, null)); pending = null; }
        else if (r[0] == "e" && steps.Count > 0 && steps[^1].L[1] == r[1]) steps[^1] = steps[^1] with { E = r };
        else if (r[0] == "o" && steps.Count > 0) steps[^1] = steps[^1] with { O = r[2] };
    Console.WriteLine($"parsed {lines.Count} rows, {steps.Count} steps");
    int Word(string[] r, int column) => System.Convert.ToInt32(r[column], 16);
    int stageStart = steps.FindIndex(s => Word(s.L, 2) == 5);
    bool five = stage == "stage5";   // its first logged step is already the first after the setup: the run starts before it (ShipReplay.NewTopViewRun)
    int setup = five ? -1 : steps.FindIndex(stageStart, s => s.E != null && Word(s.E, 18) == 0 && Word(s.L, 16) == 0);
    var first = steps[Math.Max(setup, 0)].L;
    var ship = System.Convert.FromHexString(first[23]);
    var recoil = System.Convert.FromHexString(first[24]);
    var slots = System.Convert.FromHexString(first[25]);
    var carry = new StageCarry([.. Enumerable.Range(0, 5).Select(k => (ushort)((slots[2 * k] | slots[2 * k + 1] << 8) & 0x7F))],
        (ushort)(Word(first, 6) - (five ? 1 : 0)), (ushort)Word(steps[five ? 0 : setup - 1].L, 28), (Axelay.Core.Player.Pad)Word(first, 9),
        (Axelay.Core.Player.Pad)Word(first, 10), (ushort)Word(first, 11), steps[Math.Max(setup, 0)].E is { } e0 ? Word(e0, 7) : 0,
        (ushort)(ship[0x16] | ship[0x17] << 8), ship[0x10], ship[0x11], (ushort)(recoil[0] | recoil[1] << 8));
    session.StartStage(stage, carry);
    var run = session.Run;
    int current = 0;
    var sweepRows = Environment.GetEnvironmentVariable("AXELAY_OAM_SWEEP") == "1" ? lines.Where(r => r[0] == "b").GroupBy(r => int.Parse(r[1])).ToDictionary(g => g.Key, g => g.Last()) : null;
    var sweep = sweepRows == null ? null : new OamSweep(OamSweep.DefaultShift(stage));
    run.AfterEnemies = () => { if (steps[current].K is { } k) run.Rng.State = k.AtShip; };
    run.BeforePlayerObjects = () => { if (steps[current].K is { } k) run.Rng.State = k.AtObjects; };
    for (int i = setup + 1; i < steps.Count && int.Parse(steps[i].L[1]) <= frame - 1; i++)
    {
        // a top-view stage centres on the ship, which is not driven here: its scroll comes from the capture (l row: $58-$5B at column 27,
        // $1E20 at 20), before the step (what the picture shows is the step before's) and after it
        void ScrollFromCapture()
        {
            if (stage is "stage2" or "stage4" or "stage5" or "stage6") return;
            var acc = System.Convert.FromHexString(steps[current].L[27]);
            run.HScroll.Load((uint)(acc[0] | acc[1] << 8 | acc[2] << 16 | acc[3] << 24));
            run.HScroll.SetPixels((ushort)Word(steps[current].L, 20));
        }
        current = i;
        run.Ship.Lives = 3;
        ScrollFromCapture();
        session.Step((Axelay.Core.Player.Pad)Word(steps[i].L, 7));
        ScrollFromCapture();
        if (Environment.GetEnvironmentVariable("AXELAY_S6POS") == "1" && int.Parse(steps[i].L[1]) % 300 < 2)   // stage 6 picture check: the port's layer words against the capture's f/s rows
            Console.WriteLine($"pos {steps[i].L[1]}: BG1 {run.Scroll.Bg1.Position} stage {run.Scroll.Bg1.StagePosition} BG2 {run.Scroll.Bg2.Position} stage {run.Scroll.Bg2.StagePosition} phase {run.Scroll.BasePhase} 0602 {run.HScroll.Quarter} 0604 {run.Types6?.Height0604} 1E22 {run.Six?.Camera.Bg1V} 1E26 {run.Six?.Camera.Bg2V} req {run.Script.PaletteRequest:X} bg2fetch {run.Scroll.Bg2Fetched:X} base {run.BaseBg2?.Fetched:X} bg1fetch {run.Scroll.Bg1Fetched:X}");
        if (stage is "stage3" or "stage4" or "stage5" or "stage6" && steps[i].O is { } rows)
        {
            var taken = rows.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(':')).ToDictionary(p => int.Parse(p[0]), p => p[1]);
            void Sync(Axelay.Core.Objects.ObjectRecord record, int row)
            {
                if (taken.TryGetValue(row, out var bytes)) record.FromBytes(System.Convert.FromHexString(bytes));
                else record.Kind = 0;
            }
            for (int k = 0; k < Axelay.Core.Objects.PlayerObjects.Count; k++) Sync(run.Objects.Slots[k], k + 1);
            foreach (var pool in new[] { run.Enemies.PoolA, run.Enemies.PoolB })
                for (int k = 0; k < pool.Count; k++) Sync(pool.Slots[k], (pool.AddressOf(k) - 0x1000) / 24);
            var loadout = System.Convert.FromHexString(steps[i].L[25]);
            for (int k = 0; k < 5; k++) if ((loadout[2 * k] & Axelay.Core.Player.WeaponSlots.LostBit) != 0 && !run.Weapons.Slots.IsLost(k)) run.Weapons.Slots.Lose(k);
        }
        if (steps[i].E is { } e)
        {
            var logged = System.Convert.FromHexString(e[2]);
            run.Score.Value = (uint)(logged[0] | logged[1] << 8 | logged[2] << 16);
            run.Score.NextExtend = (uint)(logged[4] | logged[5] << 8 | logged[6] << 16);
            var hi = System.Convert.FromHexString(e[3]);
            run.Score.HiScore = (uint)(hi[0] | hi[1] << 8 | hi[2] << 16);
            if (stage is "stage3" or "stage4" or "stage5" or "stage6") run.EnemyTileFrame = Word(e, 7);   // the cycle as the capture had it (the run may lag a step)
        }
        if (sweep != null && i >= sweep.Shift && sweep.Counts(Word(steps[i - sweep.Shift].L, 2)) && sweepRows!.TryGetValue(int.Parse(steps[i - sweep.Shift].L[1]), out var row))   // the stage only (the capture's mode $32 = 6 up to its clear $0B: not the setup 5, the weapon select 4, the ending $0C (M6) or the next stage the capture runs on into); the port's view after step n against the capture's buffer of step n - 1 (AXELAY_OAM_SWEEP_SHIFT: another step distance)
            sweep.Compare(int.Parse(steps[i].L[1]), OamSweep.Capture(row), OamSweep.Port(session.View().Sprites),
                [.. run.Enemies.PoolA.Slots.Where(r => !r.IsFree).Select(r => (r.Kind & 0xFF) + 0x100).Concat(run.Enemies.PoolB.Slots.Where(r => !r.IsFree).Select(r => r.Kind & 0xFF)).Distinct()],
                () => $"pool A {string.Join(" ", run.Enemies.PoolA.Slots.Where(r => !r.IsFree).Select(r => $"{r.Kind & 0xFF:X2}@{r.X >> 8},{r.Y >> 8}"))}; B {string.Join(" ", run.Enemies.PoolB.Slots.Where(r => !r.IsFree).Select(r => $"{r.Kind & 0xFF:X2}@{r.X >> 8},{r.Y >> 8}/{r.A:X}"))}");
    }
    sweep?.Report();
    // stage 6: AXELAY_S6LAG=<n> shows the step n back (the game shows 2; Mesen's screenshots fit 2 or 3: docs/stage6-findings.md section 19)
    var view = stage == "stage6" && int.TryParse(Environment.GetEnvironmentVariable("AXELAY_S6LAG"), out var s6lag) ? session.ViewSteps(s6lag) : session.View();
    if (view.Side?.Water is { } w) Console.WriteLine($"water line {w.WaterLine}, camera {w.Bg1V} / BG1 v {view.Side.Bg1VScroll} BG2 v {view.Side.Bg2VScroll} h {view.Side.Bg2HScroll}, BG1 h {view.Side.Bg1HScroll}, ripple {(w.Ripple == null ? "-" : string.Join(" ", w.Ripple.Take(4)))}, BG1 lines {w.Bg1FirstLine}-{w.Bg1EndLine}, wave {w.Bg1Wave}, surface {w.SurfaceFrame}");
    if (Environment.GetEnvironmentVariable("AXELAY_S6POS") == "1") Console.WriteLine("tile loads: " + string.Join(" ", run.Script.TileLoads.Select(a => $"{a:X2}")));
    Console.WriteLine($"{stage} from frame {first[1]} to {frame - 1}: mode {run.Mode}, position {run.Scroll.Bg1.Travelled}, request {run.Script.PaletteRequest:X}, $0602 {run.HScroll.Quarter}, " +
        $"enemies A {run.Enemies.PoolA.Slots.Count(r => !r.IsFree)} B {run.Enemies.PoolB.Slots.Count(r => !r.IsFree)}, " +
        $"band {view.Side?.Band?.ToString() ?? "-"}, mode 7 {view.Side?.Mode7 != null}, sprites {view.Sprites?.Count ?? 0}; pool B " +
        string.Join(" ", run.Enemies.PoolB.Slots.Where(r => !r.IsFree).Select(r => $"{r.Kind:X2}@{r.X >> 8},{r.Y >> 8}")));
    if (Environment.GetEnvironmentVariable("AXELAY_S6VMEM") is { Length: > 0 } vmemPath && run.Six1Video != null && run.Six2Video != null)   // stage 6: the space part's BG1 and BG2 video-memory maps (64 x 64 words each, rows of 64)
        File.WriteAllBytes(vmemPath, [.. run.Six1Video.Snapshot().Concat(run.Six2Video.Snapshot()).SelectMany(w => new[] { (byte)w, (byte)(w >> 8) })]);
    if (Environment.GetEnvironmentVariable("AXELAY_S6MAP") == "2" && run.SideGround is { } g1)   // stage 6: BG1's RAM tilemap (tile numbers, . = 0)
        for (int r = 0; r < g1.Rows; r++) Console.WriteLine($"bg1 {r,2} " + string.Join("", Enumerable.Range(0, 64).Select(c => g1.EntryAt(c, r) is var e && e == 0 ? " . " : $"{e & 0x3FF:X3}")));
    if (Environment.GetEnvironmentVariable("AXELAY_S6MAP") == "1" && run.BaseBg2 is { } bb2)   // stage 6: the base part's BG2 RAM tilemap, rows 8-20
        for (int r = 0; r < 32; r++) Console.WriteLine($"bg2 row {r}: " + string.Join(" ", Enumerable.Range(0, 64).Select(c => $"{bb2.EntryAt(c, r):X4}")));
    if (Environment.GetEnvironmentVariable("AXELAY_BG1") == "1")
        Console.WriteLine($"BG1: written {run.Bg1Written.Count} (rows {(run.Bg1Written.Count == 0 ? "-" : run.Bg1Written.Keys.Min(k => k.TileRow) + ".." + run.Bg1Written.Keys.Max(k => k.TileRow))}), position {run.Scroll.Bg1.Position}, table position {view.Bg1TablePosition}, fetched {view.Bg1Fetched}, flat {view.Bg1Flat}, shown {view.Bg1Shown}, h top {view.Bg1HScrollTop} ground {view.Bg1HScrollGround}, tables built {view.TablesBuilt}");
    if (Environment.GetEnvironmentVariable("AXELAY_SPRITES") == "1") Console.WriteLine("missing definitions: " + string.Join(" ", session.SpriteDefinitions.Missing.Select(a => $"{a:X4}")));
    if (Environment.GetEnvironmentVariable("AXELAY_SPRITES") == "1") foreach (var s in view.Sprites ?? []) Console.WriteLine($"  {s.X},{s.Y} tile {s.Tile:X3} pal {s.Palette} pri {s.Priority} {(s.Large ? "L" : "")}");
    if (Environment.GetEnvironmentVariable("AXELAY_OAM") == "1")   // the capture's sprite buffer (b rows) of the last steps against the port's sprites
    {
        var bRows = lines.Where(r => r[0] == "b").GroupBy(r => int.Parse(r[1])).ToDictionary(g => g.Key, g => g.Last());
        var last = steps.Where(s => int.Parse(s.L[1]) <= frame - 1).Select(s => int.Parse(s.L[1])).ToList();
        var mine = (view.Sprites ?? []).Where(s => s.Y < 224 && s.Y > -16).Select(s => $"{s.X},{s.Y},{s.Word:X4}").ToHashSet();
        for (int back = 0; back < 4 && back < last.Count; back++)
        {
            var b = bRows[last[^(1 + back)]];
            var bytes = System.Convert.FromHexString(b[2] + b[3]);
            var theirs = new List<string>();
            for (int k = 0; k < 128; k++)
            {
                int high = bytes[512 + k / 4] >> (2 * (k % 4));
                int x = bytes[k * 4] | (high & 1) << 8, y = bytes[k * 4 + 1];
                if (y >= 224 && y < 240) continue;
                if (y >= 240) y -= 256;
                if (y <= -16) continue;
                theirs.Add($"{(x >= 256 ? x - 512 : x)},{y},{bytes[k * 4 + 2] | bytes[k * 4 + 3] << 8:X4}");
            }
            var t = theirs.ToHashSet();
            Console.WriteLine($"capture OAM of step {last[^(1 + back)]}: {t.Count} sprites, {t.Count(mine.Contains)} equal to the port's ({mine.Count}); only theirs: {string.Join(" ", t.Where(s => !mine.Contains(s)).Take(24))}");
            if (back == 0) Console.WriteLine($"  only the port's: {string.Join(" ", mine.Where(s => !t.Contains(s)).Take(24))}");
        }
    }
    return new ShotRequest(noSprites ? view with { Sprites = [] } : view, output);
}

// s row: kind, frame, $0036, $003E, $1E22, $1E26, $1E30, words $0800-$0842, BG1 h, BG1 v, BG2 h, BG2 v, ...
static ShotRequest ShotFromCapture(string csv, int frame, string output, int lag)
{
    var rows = File.ReadLines(csv).Where(l => l.StartsWith("s,")).Select(l => l.Split(',')).ToDictionary(r => int.Parse(r[1]));
    var table = rows[frame - lag];
    var own = rows[frame];
    ushort p1 = System.Convert.ToUInt16(table[4], 16), p2 = System.Convert.ToUInt16(table[5], 16);
    int h1 = int.Parse(own[8]), h2 = int.Parse(own[10]);
    return new ShotRequest(new StageFrameView(p1, p2, true, 11, h1, h1, h2), output);
}

// l row: kind, frame, $32 $34 $36 $38 $D6 $F0 $F4 $0E70 $0E72 $0E7C $4E $5E $60 ...; f row: kind, frame, $36, BG1 h, BG2 h, BG3 h;
// b row: kind, frame, sprite buffer $1A00-$1BFF (hex), high table $1D80-$1D9F (hex). One b row per l row.
// The picture shows the scroll tables of step n and the sprites, scroll registers and ship tiles of step n - 1 (the interrupt
// writes those before step n; the tables are rebuilt live); n = the last step logged at or before F - lag (docs/ship-findings.md
// section 7: lag 3 fits most screenshots, 2 some: Mesen's screenshot timing varies by a frame).
static ShotRequest ShotFromShipCapture(StageSession session, string csv, int frame, string output, bool noSprites, bool port, int lag)
{
    // a log-stage capture folder (M4) is read as its segments in order
    var files = Directory.Exists(csv)
        ? Enumerable.Range(0, 100).Select(k => Path.Combine(csv, $"stage-{k}.csv")).TakeWhile(File.Exists).ToList()
        : [csv];
    var lines = files.SelectMany(File.ReadLines).Select(l => l.Split(',')).ToList();
    var steps = lines.Where(r => r[0] == "l").ToList();
    var buffers = lines.Where(r => r[0] == "b").ToList();
    Console.WriteLine($"parsed {lines.Count} rows, {steps.Count} steps");
    int Word(string[] r, int column) => System.Convert.ToInt32(r[column], 16);
    int n = steps.FindLastIndex(r => int.Parse(r[1]) <= frame - lag);

    // with the enemies (M4 step 9f) the run follows the original as the replay tests drive it (ShipReplay): the capture's
    // settings (h row: stage, rapid fire, difficulty, button map), lives held at 3 and the random state from the k rows (at the
    // ship's code and before the player objects; they come before their l row)
    var settings = lines.FirstOrDefault(r => r[0] == "h")?.Skip(2).Select(v => System.Convert.ToInt32(v, 16)).ToList();
    var hooks = new List<(ushort AtShip, ushort AtObjects)?>();
    (ushort, ushort)? pending = null;
    foreach (var r in lines)
        if (r[0] == "k") pending = (System.Convert.ToUInt16(r[2], 16), System.Convert.ToUInt16(r[3], 16));
        else if (r[0] == "l") { hooks.Add(pending); pending = null; }
    var enemies = settings == null ? null : session.Enemies();
    var map = settings == null ? null : new Axelay.Core.Player.ButtonMap((Axelay.Core.Player.Pad)settings[5],
        (Axelay.Core.Player.Pad)settings[6], (Axelay.Core.Player.Pad)settings[7], (Axelay.Core.Player.Pad)settings[8]);
    var run = new StageRun(session.Setup, session.ScriptRecords, session.Tables, session.SpriteDefinitions, map,
        settings?[2] ?? 2, clock: (ushort)(Word(steps[0], 6) - 1), enemies: enemies, difficulty: settings?[3] ?? 1) { StageIndex = settings?[1] ?? 0 };
    session.SetGround(run);
    int current = 0;
    if (port && lines.FirstOrDefault(r => r[0] == "e") is { } firstCycle) run.EnemyTileFrame = Word(firstCycle, 7);   // runs on from before the stage
    if (enemies != null)
    {
        run.AfterEnemies = () => { if (hooks[current] is { } k) run.Rng.State = k.AtShip; };
        run.BeforePlayerObjects = () => { if (hooks[current] is { } k) run.Rng.State = k.AtObjects; };
    }
    int shipFrame = 0;
    var sweep = OamSweep.FromEnvironment();   // stage 1 (M5 step 12z9): the port's sprites after step i against the capture's buffer of step i - 1
    var scoreRows = lines.Where(r => r[0] == "e").GroupBy(r => r[1]).ToDictionary(g => g.Key, g => g.First());
    for (int i = 0; i <= n; i++)
    {
        // before step i the interrupt streams step i - 1's frame number when the clock is even and the game not paused
        if (i > 0 && (Word(steps[i - 1], 12) & 1) == 0 && Word(steps[i - 1], 14) > 1 && (Word(steps[i - 1], 6) & 1) == 0)
            shipFrame = Word(steps[i - 1], 14);
        current = i;
        if (enemies != null) run.Ship.Lives = 3;
        run.Step((Axelay.Core.Player.Pad)Word(steps[i], 7));
        // as the replay tests: points from types not ported yet come from the capture (e rows: $0300-$0307 score and extend
        // threshold, $1E4C hi score); a raised threshold is the extra life those points gave, with its HUD drawing
        if (enemies != null && scoreRows.TryGetValue(steps[i][1], out var e))
        {
            var logged = System.Convert.FromHexString(e[2]);
            uint extend = (uint)(logged[4] | logged[5] << 8 | logged[6] << 16);
            if (i > 0 && extend != run.Score.NextExtend) { run.Ship.Lives++; run.Ship.DrawLives(); }
            run.Score.Value = (uint)(logged[0] | logged[1] << 8 | logged[2] << 16);
            var hi = System.Convert.FromHexString(e[3]);
            run.Score.HiScore = (uint)(hi[0] | hi[1] << 8 | hi[2] << 16);
            run.Score.NextExtend = extend;
        }
        if (sweep != null && i >= sweep.Shift && i - sweep.Shift < buffers.Count && sweep.Counts(Word(steps[i - sweep.Shift], 2)))   // the stage only (mode $32 = 6, up to the clear)
            sweep.Compare(int.Parse(steps[i][1]), OamSweep.Capture(buffers[i - sweep.Shift]), OamSweep.Port(run.ShownSprites),
                [.. (enemies == null ? [] : run.Enemies.PoolA.Slots.Where(r => !r.IsFree).Select(r => (r.Kind & 0xFF) + 0x100).Concat(run.Enemies.PoolB.Slots.Where(r => !r.IsFree).Select(r => r.Kind & 0xFF)).Distinct())],
                () => $"pool A {string.Join(" ", run.Enemies.PoolA.Slots.Where(r => !r.IsFree).Select(r => $"{r.Kind & 0xFF:X2}@{r.X >> 8},{r.Y >> 8}"))}; B {string.Join(" ", run.Enemies.PoolB.Slots.Where(r => !r.IsFree).Select(r => $"{r.Kind & 0xFF:X2}@{r.X >> 8},{r.Y >> 8}"))}");
    }

    sweep?.Report();
    // the registers of step n - 1 are those logged at the end of frame (its label + 2) (docs/ship-findings.md section 5)
    int registerFrame = int.Parse(steps[n - 1][1]) + 2;
    var registers = lines.First(r => r[0] == "f" && int.Parse(r[1]) == registerFrame);
    var bytes = System.Convert.FromHexString(buffers[n - 1][2] + buffers[n - 1][3]);
    int entries = bytes.Length >= 544 ? 128 : 16;
    var sprites = new List<Axelay.Core.Objects.OamEntry>();
    for (int k = 0; k < entries; k++)
    {
        int high = bytes[entries * 4 + k / 4] >> (2 * (k % 4));
        sprites.Add(new Axelay.Core.Objects.OamEntry(bytes[k * 4] | (high & 1) << 8, bytes[k * 4 + 1],
            (ushort)(bytes[k * 4 + 2] | bytes[k * 4 + 3] << 8), (high & 2) != 0));
    }
    if (port)   // the port's own picture of the same step (what the game window shows), for comparison
    {
        var (b1, b2) = run.ShownHorizontalScrolls;
        return new ShotRequest(StageFrameView.From(run, b1, b1, b2, noSprites ? [] : run.ShownSprites, run.StreamedShipFrame,
            run.ShownGlowColour, run.EnemyTileFrame), output);
    }
    int h1 = int.Parse(registers[3]), h2 = int.Parse(registers[4]);
    // log-stage captures log the enemies' tile cycle ($62) in the e rows: the value after step n is the one uploaded before it
    var cycleRow = lines.FirstOrDefault(r => r[0] == "e" && r[1] == steps[n][1]);
    int enemyFrame = cycleRow == null ? 0 : Word(cycleRow, 7) % StageRun.EnemyTileFrames;
    var view = StageFrameView.From(run, h1, h1, h2, noSprites ? [] : sprites, shipFrame,
        enemies != null ? run.ShownGlowColour : Axelay.Core.Player.Ship.ColourOfGlow(Word(steps[n - 1], 17)), enemyFrame);
    // and its BG table positions ($1E22, $1E26 after step n): this run has no enemies, so no mid-boss to move BG1 (the replay
    // tests check the port's positions against the same rows)
    if (cycleRow != null) view = view with { Bg1TablePosition = (ushort)Word(cycleRow, 16), Bg2TablePosition = (ushort)Word(cycleRow, 17) };
    // with the enemies the colours are the port's (the palette buffer after step n - 1, which the interrupt copies before step
    // n; FullPaletteReplayTests: equal to the c rows on every step, M4 step 10c); without them, for the same reason as above,
    // the palette buffer from the c rows up to step n - 1
    if (enemies != null) return new ShotRequest(view, output);
    var colours = new Dictionary<int, ushort>();
    int shownFrame = int.Parse(steps[n - 1][1]);
    foreach (var r in lines.Where(r => r[0] == "c" && int.Parse(r[1]) <= shownFrame))
        foreach (var change in r[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(':')))
            colours[int.Parse(change[0])] = System.Convert.ToUInt16(change[1], 16);
    if (colours.Count > 0) view = view with { Colours = colours };
    return new ShotRequest(view, output);
}

// Pack lookup (M10 step 1): CLI pack folder, then %AppData%/Axelay/pack, then the repository's assets/base (development).
// With none, or with --rom, the pack is built from the player's ROM (--rom, AXELAY_ROM, a ROM found in a known folder (M17 step 2,
// RomSearch), or asked for on the console).
// A found pack that is older than this build (M10 step 3b: no sound boot ROM in it) is rebuilt when it is the player's own pack
// (the one in %AppData%), otherwise refused with a "rebuild your pack" message.
// M17 step 2: for a plain run (no picture check), a ROM found by itself is built in the game window with its progress shown, and
// with none found and no console to ask on (a desktop icon, the Steam Deck's Game Mode) the window says where to put it
// (FirstRunSetup); the returned setup is run by GameHost before the game starts.
static (string? Pack, FirstRunSetup? Setup) ResolvePack(string? cliPack, string? romArg, bool window)
{
    var userDir = Axelay.Convert.PackSetup.DefaultUserPackDir;
    if (romArg == null)
    {
        var found = Axelay.Convert.PackSetup.Resolve(cliPack, userDir, FindBasePack());
        if (found != null)
        {
            if (window && IsUserPack(found) && Axelay.Convert.PackSetup.Damage(found, Axelay.Convert.PackSetup.DefaultStampFile,
                    () => Console.WriteLine("Checking the game's data...")) is { } damage)
            {
                Console.Error.WriteLine($"The asset pack in {found} is damaged: {damage}");
                return (null, NewSetup(RomSearch.DefaultFolders(), damage));
            }
            var outdated = Axelay.Convert.PackSetup.OutdatedMessage(found);
            if (outdated == null) return (found, null);
            Console.WriteLine(outdated);
            if (!IsUserPack(found)) return (null, null);
        }
        romArg = Environment.GetEnvironmentVariable("AXELAY_ROM");
        if (string.IsNullOrWhiteSpace(romArg))
        {
            var folders = RomSearch.DefaultFolders();
            var search = RomSearch.Find(folders);
            if (search.Found != null) Console.WriteLine($"Found your ROM: {search.Found}");
            if (window && (search.Found != null || Console.IsInputRedirected))
                return (null, NewSetup(folders));
            romArg = search.Found;
        }
        if (string.IsNullOrWhiteSpace(romArg))
        {
            if (Console.IsInputRedirected) return (null, null);
            Console.WriteLine(found == null
                ? "No asset pack found. The game builds one once from your own copy of Axelay (SNES, USA)."
                : "The game will rebuild it from your own copy of Axelay (SNES, USA).");
            Console.WriteLine("It looks for the ROM file in: " + string.Join(", ", RomSearch.DefaultFolders()));
            Console.Write("Path to the ROM file (.sfc/.smc, no header), or Enter to quit: ");
            romArg = Console.ReadLine()?.Trim().Trim('"');
            if (string.IsNullOrEmpty(romArg)) return (null, null);
        }
    }
    BuildPack(romArg, userDir, Console.WriteLine);
    return (userDir, null);
}

// only the player's own pack is ever built again; a pack given as a folder is left alone
static bool IsUserPack(string dir) =>
    string.Equals(Path.GetFullPath(dir), Path.GetFullPath(Axelay.Convert.PackSetup.DefaultUserPackDir), StringComparison.OrdinalIgnoreCase);

static FirstRunSetup NewSetup(IReadOnlyList<string> folders, string? damage = null) => new(folders, RomSearch.Find,
    (rom, log) => BuildPack(rom, Axelay.Convert.PackSetup.DefaultUserPackDir, line => { Console.WriteLine(line); log(line); }), damage: damage);

static void BuildPack(string romPath, string packDir, Action<string> log)
{
    var rom = Axelay.Convert.PackSetup.LoadReferenceRom(romPath);
    Axelay.Convert.PackSetup.Build(rom, packDir, log, Axelay.Convert.BootRomFile.Load(null, romPath));
    if (IsUserPack(packDir)) Axelay.Convert.PackSetup.RememberGood(packDir, Axelay.Convert.PackSetup.DefaultStampFile);   // the build checked it
}
