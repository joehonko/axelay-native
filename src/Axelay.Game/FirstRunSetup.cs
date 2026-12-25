namespace Axelay.Game;

/// <summary>
/// The first-run screen in the game window (M17 step 2), for when there is no pack and no console to ask on: it says where to
/// put the ROM ("check again" and "quit" on pad and keys), builds the pack from a ROM it finds on a background thread, and
/// shows the build's progress and result. Framework-free: <see cref="GameHost"/> feeds it the buttons and draws
/// <see cref="Rows"/> with the options menu's font. Also for a pack that is there but damaged: it says so, and builds a new one
/// only when the player asks, since that replaces the old one.
/// </summary>
public sealed class FirstRunSetup
{
    public enum Phase { Damaged, NeedRom, Building, Ready, Failed }

    /// <summary>Characters per row on the screen; longer lines (paths, error messages) wrap.</summary>
    public const int Columns = 56;

    /// <summary>Seconds the "pack ready" result stays up before the game starts.</summary>
    public const double ReadySeconds = 2.0;

    private readonly IReadOnlyList<string> _folders;
    private readonly Func<IReadOnlyList<string>, RomSearchResult> _search;
    private readonly Action<string, Action<string>> _build;
    private readonly Func<Action, Task> _run;
    private readonly string? _damage;
    private readonly object _lock = new();
    private readonly List<string> _log = [];
    private Task? _task;
    private string? _error;
    private double _startedAt = -1, _readyAt = -1;

    /// <param name="folders">The folders searched (<see cref="RomSearch.Folders"/>), also listed on the screen.</param>
    /// <param name="search">The ROM search (<see cref="RomSearch.Find"/>).</param>
    /// <param name="build">Builds the pack from the ROM at the given path, reporting progress lines; throws on failure.</param>
    /// <param name="run">Runs the build (default: on a background thread; tests run it at once).</param>
    /// <param name="damage">What is wrong with the pack that is there (null: there is none, a first run).</param>
    public FirstRunSetup(IReadOnlyList<string> folders, Func<IReadOnlyList<string>, RomSearchResult> search,
        Action<string, Action<string>> build, Func<Action, Task>? run = null, string? damage = null)
    {
        _folders = folders;
        _search = search;
        _build = build;
        _run = run ?? Task.Run;
        _damage = damage;
        if (damage != null) State = Phase.Damaged;
    }

    public Phase State { get; private set; } = Phase.NeedRom;

    /// <summary>The ROM being (or last) built from.</summary>
    public string? Rom { get; private set; }

    /// <summary>The files of the last search that looked like ROMs but are not the supported version.</summary>
    public IReadOnlyList<string> Rejected { get; private set; } = [];

    /// <summary>True once the "pack ready" result has been shown long enough: the host starts the game.</summary>
    public bool Finished(double now) => State == Phase.Ready && _readyAt >= 0 && now - _readyAt >= ReadySeconds;

    /// <summary>Once, when the window opens: a first run looks for the ROM at once; a damaged pack waits for the player.</summary>
    public void Begin(double now)
    {
        if (State != Phase.Damaged) CheckAgain(now);
    }

    /// <summary>Looks for the ROM again (the "check again" button, "build again" for a damaged pack, and once at a first run's start); a ROM found starts the build.</summary>
    public void CheckAgain(double now)
    {
        if (State is Phase.Building or Phase.Ready) return;
        var result = _search(_folders);
        Rejected = result.Rejected;
        if (result.Found == null) { State = Phase.NeedRom; _error = null; return; }
        StartBuild(result.Found, now);
    }

    /// <summary>Builds from a ROM already known (found before the window opened).</summary>
    public void StartBuild(string rom, double now)
    {
        Rom = rom;
        State = Phase.Building;
        _error = null;
        _startedAt = now;
        _readyAt = -1;
        lock (_lock) _log.Clear();
        _task = _run(() => _build(rom, line => { lock (_lock) _log.Add(line); }));
    }

    /// <summary>Called every frame: moves on when the build has ended.</summary>
    public void Poll(double now)
    {
        if (State != Phase.Building || _task is not { IsCompleted: true } task) return;
        if (task.IsCompletedSuccessfully) { State = Phase.Ready; _readyAt = now; return; }
        var e = task.Exception?.GetBaseException();
        _error = e is Axelay.Convert.PackSetupException ? e.Message : $"{e?.GetType().Name}: {e?.Message}";
        State = Phase.Failed;
    }

    /// <summary>The screen's rows for <see cref="ToastOverlay.DrawMenu"/>.</summary>
    public IReadOnlyList<MenuRow> Rows(double now, bool pad)
    {
        var rows = new List<MenuRow> { new(_damage == null ? "AXELAY - FIRST RUN" : "AXELAY - GAME DATA", MenuRowKind.Title), new("", MenuRowKind.Blank) };
        void Text(string text, MenuRowKind kind)
        {
            foreach (var line in Wrap(text, Columns)) rows.Add(new(line, kind));
        }
        string again = pad ? "A: check again" : "Enter: check again", quit = pad ? "B: quit" : "Esc: quit";
        switch (State)
        {
            case Phase.Damaged:
                Text("The game's data (the pack built from your ROM) is damaged or does not fit this version:", MenuRowKind.Item);
                Text(_damage!, MenuRowKind.Description);
                rows.Add(new("", MenuRowKind.Blank));
                Text("The game can build it again from your ROM. This replaces the old data. Settings are kept.", MenuRowKind.Item);
                rows.Add(new("", MenuRowKind.Blank));
                rows.Add(new($"{(pad ? "A" : "Enter")}: build again    {quit}", MenuRowKind.Hint));
                break;
            case Phase.NeedRom:
                Text("The game builds its data once from your own copy of Axelay (SNES, USA). No ROM was found.", MenuRowKind.Item);
                rows.Add(new("", MenuRowKind.Blank));
                Text("Put the ROM file (.sfc or .smc, no header) in one of these folders:", MenuRowKind.Item);
                foreach (var folder in _folders) Text("  " + folder, MenuRowKind.Selected);
                if (Rejected.Count > 0)
                {
                    rows.Add(new("", MenuRowKind.Blank));
                    Text("Not the supported version (USA, no header):", MenuRowKind.Heading);
                    foreach (var file in Rejected.Take(3)) Text("  " + Path.GetFileName(file), MenuRowKind.Item);
                }
                rows.Add(new("", MenuRowKind.Blank));
                rows.Add(new($"{again}    {quit}", MenuRowKind.Hint));
                break;
            case Phase.Building:
            case Phase.Ready:
                Text("ROM: " + Rom, MenuRowKind.Item);
                rows.Add(new("", MenuRowKind.Blank));
                lock (_lock)
                    foreach (var line in _log) Text(line, MenuRowKind.Description);
                if (State == Phase.Building)
                {
                    int seconds = (int)Math.Max(0, now - _startedAt);
                    rows.Add(new($"Working{new string('.', 1 + seconds % 3),-3} {seconds} s", MenuRowKind.Selected));
                }
                else rows.Add(new("Starting the game...", MenuRowKind.Selected));
                break;
            case Phase.Failed:
                Text("ROM: " + Rom, MenuRowKind.Item);
                rows.Add(new("", MenuRowKind.Blank));
                Text("The pack could not be built:", MenuRowKind.Heading);
                Text(_error ?? "", MenuRowKind.Item);
                rows.Add(new("", MenuRowKind.Blank));
                rows.Add(new($"{again}    {quit}", MenuRowKind.Hint));
                break;
        }
        return rows;
    }

    /// <summary>Splits <paramref name="text"/> into lines of at most <paramref name="width"/> characters, at spaces where it can
    /// and inside long words (paths) where it must.</summary>
    public static IEnumerable<string> Wrap(string text, int width)
    {
        var indent = new string(' ', Math.Min(text.Length - text.TrimStart(' ').Length, width / 2));   // kept on every line
        var line = indent;
        foreach (var word in text.TrimStart(' ').Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word;
            if (line.Length > indent.Length && line.Length + 1 + w.Length > width) { yield return line; line = indent; }
            if (line.Length > indent.Length) line += " ";
            while (line.Length + w.Length > width)
            {
                int take = width - line.Length;
                yield return line + w[..take];
                line = indent;
                w = w[take..];
            }
            line += w;
        }
        if (line.Length > indent.Length) yield return line;
    }
}
