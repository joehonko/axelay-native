// stage-transition.cs: M5 step 9d check of the game's stage switch (Axelay.Game StageSession). Drives the game's stage 1 with the
// stage 1 capture's pads (l rows) and the random state from its k rows (as Program.cs --shot-ship with enemies), lives held at 3,
// until the stage clear (or the capture's end: then StartStage directly); then the faded hold and stage 2's run as the game starts it, played on with no buttons. Prints the steps
// where the stage, the mode or the session's stage changed, and stage 2's state after <steps>.
// Usage: dotnet build tools/analysis/stage-transition.cs -o <dir>
//        dotnet <dir>/stage-transition.dll assets/base captures/stage-20261017 [stage 2 steps, default 1200]
// Research aid; outputs are not committed.
#:project ../../src/Axelay.Game/Axelay.Game.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true
using Axelay.Assets.Pack;
using Axelay.Core.Player;
using Axelay.Core.Stage;
using Axelay.Game;

var session = new StageSession(Pack.Load(args[0]), "stage1");
var lines = Enumerable.Range(0, 100).Select(k => Path.Combine(args[1], $"stage-{k}.csv")).TakeWhile(File.Exists)
    .SelectMany(File.ReadLines).Select(l => l.Split(',')).ToList();
int stage2Steps = args.Length > 2 ? int.Parse(args[2]) : 1200;
var steps = new List<(int Frame, Pad Pad, (ushort AtShip, ushort AtObjects)? K)>();
(ushort, ushort)? pending = null;
foreach (var r in lines)
    if (r[0] == "k") pending = (Convert.ToUInt16(r[2], 16), Convert.ToUInt16(r[3], 16));
    else if (r[0] == "l") { steps.Add((int.Parse(r[1]), (Pad)Convert.ToInt32(r[7], 16), pending)); pending = null; }
int current = 0;
void Hook(StageRun run)
{
    run.AfterEnemies = () => { if (session.Name == "stage1" && steps[current].K is { } k) run.Rng.State = k.AtShip; };
    run.BeforePlayerObjects = () => { if (session.Name == "stage1" && steps[current].K is { } k) run.Rng.State = k.AtObjects; };
}
Hook(session.Run);
string State() => $"{session.Name} mode {session.Run.Mode} position {session.Run.Scroll.Bg1.Travelled} score {session.Run.Score.Value:X} " +
                  $"lives {session.Run.Ship.Lives} stage index {session.Run.StageIndex} loadout {string.Join(' ', Enumerable.Range(0, 5).Select(k => session.Run.Weapons.Slots[k]))}";
var last = State().Split(" position")[0];
for (int i = 0; i < steps.Count && session.Name == "stage1"; i++)
{
    current = i;
    var run = session.Run;
    if (run.Mode == StageMode.Play) run.Ship.Lives = 3;
    session.Step(run.Mode == StageMode.StageClear ? Pad.None : steps[i].Pad);
    var now = State().Split(" position")[0];
    if (now != last) { Console.WriteLine($"step {i} (frame {steps[i].Frame}): {State()}"); last = now; }
}
// the hold may outlast the capture's stage 1 part: run it out; without a clear (the game's run need not follow the capture to the boss's
// end) the switch is called as the clear calls it
for (int i = 0; i < 200 && session.Name == "stage1"; i++) session.Step();
if (session.Name == "stage1") { Console.WriteLine($"no stage clear: {State()}; switching as the clear does"); session.Progress.StageClear(session.Run); session.StartStage("stage2", StageCarry.From(session.Run)); }
Console.WriteLine($"after the hold: {State()}");
for (int i = 0; i < stage2Steps; i++) session.Step(i % 2 == 0 ? Pad.B : Pad.None);
var view = session.View();
Console.WriteLine($"after {stage2Steps} stage 2 steps: {State()}; side view {view.Side != null}, stars {view.Side?.Stars != null}, sprites {view.Sprites?.Count}");
Console.WriteLine($"missing sprite definitions: {string.Join(" ", session.SpriteDefinitions.Missing.Select(a => $"{a:X4}"))}");
