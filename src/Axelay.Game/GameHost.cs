using System.Diagnostics;
using Axelay.Core.Flow;
using Axelay.Core.Stage;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Axelay.Game;

/// <summary>A picture to render once and save, then quit; with <paramref name="NativeSize"/> the native picture at that size.</summary>
public sealed record ShotRequest(StageFrameView View, string OutputPath, (int Width, int Height)? NativeSize = null);

/// <summary>
/// Window, fixed-step loop and presentation (decision 0002; host lessons from the earlier NES port): our own step timing
/// (<see cref="FramePacer"/>, 60.0988 Hz) with <c>IsFixedTimeStep = false</c>, vsync, no sleeping while unfocused, long
/// stalls clamped. The game logic runs in <see cref="StageSession"/>, the picture in <see cref="StageRenderer"/>.
/// Host keys: Esc quit; with --dev (<see cref="Dev"/>, M9 step 7) also P freeze (host), N one step (while frozen), F5 restart
/// the stage, F2 reference / native picture, F12 save the reference picture (PNG in the current folder). Enter is only Start. Game controls: <see cref="Controls"/>.
/// </summary>
public sealed class GameHost : Microsoft.Xna.Framework.Game
{
    public const int Width = 256, Height = 224;

    private readonly GraphicsDeviceManager _graphics;
    private StageSession _session;   // null only while the first-run screen is up (M17 step 2)
    private FirstRunSetup? _setup;
    private readonly Func<StageSession>? _startGame;
    private readonly bool _mute;
    private readonly ShotRequest? _shot;
    private readonly FramePacer _pacer = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly FrameLog? _log;
    private GameAudio? _audio;
    private IStageRenderer? _renderer;
    private MenuRenderer? _menu;
    private WeaponSelectPicture? _weaponPicture;
    private ContinuePicture? _continuePicture;
    private TitlePicture? _titlePicture;
    private SetupPicture? _setupPicture;
    private LogoPicture? _logoPicture;
    private IntroPicture? _introPicture;
    private IntroPicture? _endingPicture;
    private FlowMode _lastScreen;
    private int _rendererStage = -1;
    private int _holdFrames;
    private KeyboardState _previousKeys;
    private bool _paused, _reference, _saveShot, _holdEnter;
    private string _toast = "";

    private Settings _settings;
    private ControlMap _controls = ControlMap.Default();
    private int _rebind = -1;   // index into ControlMap.Buttons12 while rebinding, -1 = off
    private GamePadState _previousPad;
    private string _flash = "";
    private double _flashUntil;

    /// <param name="mute">No sound (--mute wins over the settings; picture checks never play it).</param>
    /// <param name="settings">The options (null: read from the settings file; picture checks use the defaults).</param>
    public GameHost(StageSession session, ShotRequest? shot = null, bool mute = false, Settings? settings = null)
        : this(session, null, null, shot, mute, settings) { }

    /// <summary>The first run (M17 step 2): the window shows <paramref name="setup"/> (where to put the ROM, the pack build) and
    /// then starts the game with the session <paramref name="startGame"/> makes from the new pack.</summary>
    public GameHost(FirstRunSetup setup, Func<StageSession> startGame, bool mute = false)
        : this(null, setup, startGame, null, mute, null) { }

    private GameHost(StageSession? session, FirstRunSetup? setup, Func<StageSession>? startGame, ShotRequest? shot, bool mute, Settings? settings)
    {
        _session = session!;
        _setup = setup;
        _startGame = startGame;
        _mute = mute;
        _shot = shot;
        _settings = settings ?? (shot == null ? Settings.Load() : new Settings());
        if (Enum.TryParse<DisplayFilter>(Environment.GetEnvironmentVariable("AXELAY_FILTER"), true, out var envFilter)) _settings = _settings with { Filter = envFilter };   // for picture checks
        if (Enum.TryParse<AudioFilter>(Environment.GetEnvironmentVariable("AXELAY_AUDIO"), true, out var envAudio)) _settings = _settings with { AudioFilter = envAudio };
        _controls = ControlMap.FromSettings(_settings);
        _log = shot == null ? FrameLog.FromEnvironment(_clock) : null;
        // the settings' Mute only sets the volume to 0 (ApplyAudioSettings), so the menu can turn the sound back on (M14)
        _audio = shot == null && !mute && session != null ? GameAudio.TryCreate(session.Pack) : null;
        ApplyAudioSettings();
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = _settings.Fullscreen ? GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Width : Width * _settings.WindowScale,
            PreferredBackBufferHeight = _settings.Fullscreen ? GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Height : Height * _settings.WindowScale,
            SynchronizeWithVerticalRetrace = _settings.Vsync,
            HardwareModeSwitch = false,   // fullscreen = a borderless window at the desktop's size
            IsFullScreen = _settings.Fullscreen,
            GraphicsProfile = GraphicsProfile.HiDef,
        };
        IsFixedTimeStep = false;
        InactiveSleepTime = TimeSpan.Zero;
        Window.AllowUserResizing = true;
        Window.Title = "Axelay";
    }

    protected override void Initialize()
    {
        if (_setup != null) _setup.CheckAgain(_clock.Elapsed.TotalSeconds);
        else PrepareSession();
        base.Initialize();
    }

    private void PrepareSession()
    {
        _session.Flow.SelectedMode = ModeOverride ?? _settings.GameMode;
        // --boss / --skip ran their first run ahead before the mode was known (M14): run it again in the chosen mode
        if (_shot == null && (_session.SkipToBoss || _session.SkipSteps > 0) && _session.Flow.PlayMode != _session.Flow.SelectedMode) _session.Restart();
    }

    /// <summary>The first-run screen's frame: check again (A, Start, Enter, Space), quit (B, Back, Esc; not while building),
    /// fullscreen (F11, Alt+Enter); when the pack is ready, the game starts.</summary>
    private void SetupStep()
    {
        var setup = _setup!;
        double now = _clock.Elapsed.TotalSeconds;
        var keys = Keyboard.GetState();
        var pad = GamePad.GetState(PlayerIndex.One);
        bool Key(Keys k) => keys.IsKeyDown(k) && !_previousKeys.IsKeyDown(k);
        bool Button(Buttons b) => pad.IsButtonDown(b) && !_previousPad.IsButtonDown(b);
        bool alt = keys.IsKeyDown(Keys.LeftAlt) || keys.IsKeyDown(Keys.RightAlt);
        if (Key(Keys.F11) || alt && Key(Keys.Enter)) ToggleFullscreen();
        else if (Key(Keys.Enter) || Key(Keys.Space) || Button(Buttons.A) || Button(Buttons.Start)) setup.CheckAgain(now);
        if (setup.State != FirstRunSetup.Phase.Building && (Key(Keys.Escape) || Button(Buttons.B) || Button(Buttons.Back))) Exit();
        _previousKeys = keys;
        _previousPad = pad;
        _setupPad = pad.IsConnected;
        setup.Poll(now);
        _pacer.Reset();
        Window.Title = "Axelay - first run";
        if (!setup.Finished(now)) return;
        _session = _startGame!();
        _setup = null;
        _audio = !_mute ? GameAudio.TryCreate(_session.Pack) : null;
        ApplyAudioSettings();
        PrepareSession();
        _holdEnter = true;   // the Enter that chose "check again" is not the game's Start
    }

    private bool _setupPad;

    protected override void LoadContent()
    {
        NewRenderer();
    }

    /// <summary>The renderer of the session's stage (top or side view), made again whenever another stage starts.</summary>
    private void NewRenderer()
    {
        if (_session == null || !_session.HasRun || _rendererStage == _session.StageVersion && _renderer != null) return;
        _renderer?.Dispose();
        _renderer = _session.Run.Water != null
            ? new FloodedViewRenderer(GraphicsDevice, _session, Path.Combine(AppContext.BaseDirectory, "Flooded.mgfxo"))
            : _session.SideView
            ? new SideViewRenderer(GraphicsDevice, _session, Path.Combine(AppContext.BaseDirectory, "SideView.mgfxo"))
            : new StageRenderer(GraphicsDevice, _session, Path.Combine(AppContext.BaseDirectory, "Stage.mgfxo"));
        _rendererStage = _session.StageVersion;
    }

    protected override void UnloadContent()
    {
        _renderer?.Dispose();
        _post?.Dispose();
        _menu?.Dispose();
        _overlay?.Dispose();
        _audio?.Dispose();
        _log?.Write();
    }

    protected override void Update(GameTime gameTime)
    {
        if (_shot != null) { base.Update(gameTime); return; }
        if (_setup != null) { SetupStep(); base.Update(gameTime); return; }
        _log?.BeginUpdate();
        var keys = Keyboard.GetState();
        var before = _previousKeys;   // Pressed is also read below, after _previousKeys moves on (N stepped nothing before)
        var padState = GamePad.GetState(PlayerIndex.One);
        if (_rebind >= 0)
        {
            RebindStep(keys, before, padState);
            _pacer.Reset();
            if (_rebind < 0) HoldPressedButtons();
            if (_rebind < 0 && !_paused) _audio?.Freeze(false);
            _previousKeys = keys;
            Window.Title = $"Axelay - REBIND: press a key (or gamepad button) for {ControlMap.Buttons12[Math.Max(_rebind, 0)]} ({_rebind + 1}/12), D-pad skips, Esc cancels{_flash}";
            base.Update(gameTime);
            return;
        }
        if (_menuOpen)
        {
            MenuStep(keys, before, padState, _previousPad);
            _previousPad = padState;
            _pacer.Reset();
            _previousKeys = keys;
            Window.Title = "Axelay - OPTIONS";
            base.Update(gameTime);
            return;
        }
        bool Pressed(Keys k) => HostKeys.Pressed(k, keys, before, Dev);   // P, N, F5, F2, F12 only with --dev (M9 step 7)
        var padBefore = _previousPad;
        _previousPad = padState;
        if (Pressed(Keys.F1) || MenuInput.Opens(padState, padBefore)) { OpenMenu(); _previousKeys = keys; base.Update(gameTime); return; }
        if (Pressed(Keys.OemPlus) || Pressed(Keys.Add)) ChangeScale(1);
        if (Pressed(Keys.OemMinus) || Pressed(Keys.Subtract)) ChangeScale(-1);
        if (Pressed(Keys.Escape)) Exit();
        if (Pressed(Keys.P)) { _paused = !_paused; _pacer.Reset(); _audio?.Freeze(_paused); }
        if (Pressed(Keys.F5)) _session.Restart();
        if (Pressed(Keys.F2)) _reference = !_reference;
        if (Pressed(Keys.F3)) { _rebind = 0; _audio?.Freeze(true); _previousPad = GamePad.GetState(PlayerIndex.One); _previousKeys = keys; _flash = ""; base.Update(gameTime); return; }
        if (Pressed(Keys.F4)) ResetControls();
        if (Pressed(Keys.F12)) _saveShot = true;
        bool altEnter = (keys.IsKeyDown(Keys.LeftAlt) || keys.IsKeyDown(Keys.RightAlt)) && Pressed(Keys.Enter);
        if (Pressed(Keys.F11) || altEnter) ToggleFullscreen();
        if (Pressed(Keys.F10)) ToggleIntegerScale();
        if (Pressed(Keys.F9)) ToggleBend();
        if (Pressed(Keys.F8)) ToggleVsync();
        if (Pressed(Keys.F6)) ToggleGameMode();
        if (Pressed(Keys.F7)) CycleFilter(1);
        _previousKeys = keys;
        _holdEnter = HostKeys.HoldEnter(_holdEnter, altEnter, keys);
        var gameKeys = HostKeys.GameKeys(keys, _holdEnter);   // Enter is the pad's Start; Alt+Enter is the fullscreen key, not Start

        int steps = _pacer.Advance(_clock.Elapsed.TotalSeconds, _graphics.SynchronizeWithVerticalRetrace);
        if (_paused) steps = Pressed(Keys.N) ? 1 : 0;
        var pad = _padHold.Apply(Controls.Read(gameKeys, padState, _controls));   // unchanged unless a menu press is still held
        for (int i = 0; i < steps; i++)
        {
            if (_holdFrames > 0) { _holdFrames--; _audio?.Frame([]); continue; }   // the original's long steps (GameFlow.StepFrames)
            _session.Step(pad);
            var sound = _session.TakeSoundEvents();
            _audio?.Frame(sound);
            _holdFrames = _session.Flow.StepFrames - 1;
            _stepFrames = _session.Flow.StepFrames;
            KeepMotionView();
        }
        _audio?.Update();
        if (_log != null && _log.QuitAfterSeconds > 0 && _clock.Elapsed.TotalSeconds > _log.QuitAfterSeconds) Exit();

        if (_clock.Elapsed.TotalSeconds > _flashUntil) _flash = "";
        Window.Title = _session.ShowsStage ? PlayTitle()
            : $"Axelay - {FlowName()} - step {_session.Steps}{(_paused ? " frozen" : "")}{_toast}{_flash}";
        _log?.EndUpdate(steps, _audio?.QueuedMs ?? 0, _audio?.Dropped ?? 0);
        base.Update(gameTime);
    }

    // the screen the flow is on and what it takes (the screens not drawn natively yet are black: M6 steps 5-7)
    private string FlowName()
    {
        var flow = _session.Flow;
        return flow.Mode switch
        {
            FlowMode.WeaponSelect when flow.Sub == 4 => $"WEAPON SELECT stage {flow.Progress.StageIndex + 1}: Left/Right choose, fire or Start confirm slot {Math.Min(flow.Slot + 1, 3)} of 3, Y/X back",
            FlowMode.Continue when flow.Sub == 8 => flow.Progress.Continues > 0
                ? $"CONTINUE {(flow.Timer >> 8) - 1}: Start (continues left {flow.Progress.Continues})" : "GAME OVER",
            FlowMode.Title => "TITLE: Up/Down choose, Start",
            FlowMode.Options => "SET UP: Up/Down line, Left/Right value, a button on a button line, Start back",
            FlowMode.Logo => "KONAMI: Start skips",
            FlowMode.Intro => "INTRO: any button skips",
            FlowMode.Ending => $"ENDING {flow.Sub}",
            _ when flow.InDemo => "DEMO: any button to the title",
            var mode => $"{mode} {flow.Sub}",
        };
    }

    private string PlayTitle()
    {
        var s = _session.Scroll;
        var run = _session.Run;
        return $"Axelay - {_session.Name} {(_paused ? "frozen " : "")}{(run.Paused ? "PAUSE " : "")}step {_session.Steps} {s.Phase} " +
               $"weapon {run.Weapons.Slots[run.Ship.Slot] & 0x7F}{(run.Weapons.Slots.IsLost(run.Ship.Slot) ? " (lost)" : "")} " +
               $"BG1 {s.Bg1.Travelled} px ({s.Bg1.Speed / 256.0:0.###}/step) BG2 {s.Bg2.Travelled} px ({s.Bg2.Speed / 256.0:0.###}/step) " +
               $"- {(_reference ? "reference 256x224" : "native")} - {_pacer.StepRate:0.###} steps/s" +
               $"{(_pacer.Locked ? " (locked to the screen)" : "")}{(Motion ? " - smooth motion" : "")}{_toast}{_flash}";
    }

    /// <summary>One update of rebind mode: the next new key (or gamepad button) goes onto the button asked for; Esc cancels (what was
    /// bound so far stays, and is saved).</summary>
    private void RebindStep(KeyboardState keys, KeyboardState before, GamePadState pad)
    {
        var prevPad = _previousPad;
        _previousPad = pad;
        var button = ControlMap.Buttons12[_rebind];
        bool done = false;
        if (keys.IsKeyDown(Keys.Escape) && !before.IsKeyDown(Keys.Escape))
        {
            _rebind = -1;
            ChangeSetting(_controls.ToSettings(_settings), "rebinding cancelled (kept what was set)");
            return;
        }
        foreach (var key in keys.GetPressedKeys())
            if (!before.IsKeyDown(key) && _controls.Bind(button, key)) { done = true; break; }
        // a pad alone cannot bind the keys' directions (the pad's are fixed): the D-pad or stick skips a prompt, keeping its binding
        if (!done && MenuInput.DirectionPressed(pad, prevPad)) done = true;
        if (!done && pad.IsConnected)
            foreach (var b in ControlMap.PadRebindable)
                if (b == button)
                {
                    foreach (var pb in PadChoices)
                        if (pad.IsButtonDown(pb) && !prevPad.IsButtonDown(pb) && _controls.Bind(button, pb)) { done = true; break; }
                }
        if (!done) return;
        if (++_rebind >= ControlMap.Buttons12.Length)
        {
            _rebind = -1;
            ChangeSetting(_controls.ToSettings(_settings), "controls saved");
        }
    }

    private static readonly Buttons[] PadChoices =
    [
        Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.LeftShoulder, Buttons.RightShoulder, Buttons.LeftTrigger,
        Buttons.RightTrigger, Buttons.Start, Buttons.Back,
    ];

    /// <summary>Takes the new options, shows what changed in the window title for a few seconds and saves them.</summary>
    private void ChangeSetting(Settings next, string message)
    {
        _settings = next;
        _flash = $" - {message}{(_settings.Save() ? "" : " (not saved)")}";
        _flashUntil = _clock.Elapsed.TotalSeconds + 4;
    }

    /// <summary>ApplyChanges resets the back buffer to the preferred size, so that size must always match the mode: the desktop's in fullscreen, the window's otherwise (else the picture lands in a corner).</summary>
    private void ApplyDisplay()
    {
        if (_graphics.IsFullScreen)
        {
            var mode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            _graphics.PreferredBackBufferWidth = mode.Width;
            _graphics.PreferredBackBufferHeight = mode.Height;
        }
        else
        {
            _graphics.PreferredBackBufferWidth = Width * _settings.WindowScale;
            _graphics.PreferredBackBufferHeight = Height * _settings.WindowScale;
        }
        _graphics.ApplyChanges();
    }

    private void ToggleFullscreen()
    {
        var next = OptionsMenu.Change(MenuItemId.Fullscreen, _settings, 1);
        bool on = next.Fullscreen;
        _graphics.IsFullScreen = on;
        ApplyDisplay();
        _pacer.Reset();
        ChangeSetting(next, on ? "fullscreen" : "windowed");
    }

    /// <summary>Command-line --mode for this run (not saved); null: the settings file's choice.</summary>
    public GameMode? ModeOverride { get; init; }

    /// <summary>--dev: the developer keys P, N, F5, F2 and F12 work (<see cref="HostKeys"/>).</summary>
    public bool Dev { get; init; }

    /// <summary>F6 (M9 step 1, decision 0006): classic or new, chosen on the title or the set-up screen; it applies at the next new game.</summary>
    private void ToggleGameMode()
    {
        var mode = _session.Flow.Mode;
        if (mode is not (FlowMode.Title or FlowMode.Options))
        {
            _flash = " - game mode can be changed on the title or set-up screen";
            _flashUntil = _clock.Elapsed.TotalSeconds + 4;
            return;
        }
        var next = _session.Flow.SelectedMode == GameMode.Classic ? GameMode.New : GameMode.Classic;
        _session.Flow.SelectedMode = next;
        ChangeSetting(_settings with { GameMode = next }, $"game mode: {next.ToString().ToLowerInvariant()}");
    }

    // ---- the on-screen options menu (M9 step 2): F1 or the pad's Select and Start together open it (M17 step 3); the game is
    // frozen while it is open ----
    private bool _menuOpen;
    private readonly MenuState _menuState = new();
    private PadHold _padHold;
    private IReadOnlyList<MenuRow> MenuRows() =>
        OptionsMenu.Rows(_settings, new MenuContext(_audio != null, _session.Flow.Mode is FlowMode.Title or FlowMode.Options,
            GamePad.GetState(PlayerIndex.One).IsConnected, _menuState.QuitArmed), _menuState.Item);

    private void OpenMenu() { _menuOpen = true; _menuState.Reset(); _audio?.Freeze(true); _pacer.Reset(); }
    private void CloseMenu() { _menuOpen = false; _menuState.Reset(); HoldPressedButtons(); if (!_paused) _audio?.Freeze(false); _pacer.Reset(); }

    /// <summary>The buttons down now stay out of the game until let go: the press that closed the menu (Enter, A, Start) or ended
    /// rebinding is not the game's.</summary>
    private void HoldPressedButtons() =>
        _padHold.Hold(Controls.Read(HostKeys.GameKeys(Keyboard.GetState()), GamePad.GetState(PlayerIndex.One), _controls));

    private void ApplyAudioSettings() { if (_audio == null) return; _audio.Volume = _settings.Mute ? 0 : _settings.Volume; _audio.Filter = _settings.AudioFilter; }

    /// <summary>One update with the menu open: keys and pad to commands (<see cref="MenuInput"/>), then each command through the
    /// cursor (<see cref="MenuState"/>) to a change, close or quit.</summary>
    private void MenuStep(KeyboardState keys, KeyboardState before, GamePadState pad, GamePadState padBefore)
    {
        foreach (var command in MenuInput.Commands(keys, before, pad, padBefore))
        {
            var action = _menuState.Apply(command);
            if (action.Kind == MenuActionKind.Close) { CloseMenu(); return; }
            if (action.Kind == MenuActionKind.Quit) { Exit(); return; }
            if (action.Kind == MenuActionKind.Change) ChangeItem(action.Item, action.Step);
            if (!_menuOpen) return;   // rebinding took over
        }
    }

    private void ChangeItem(MenuItemId id, int step)
    {
        switch (id)
        {
            case MenuItemId.Fullscreen: ToggleFullscreen(); break;
            case MenuItemId.WindowScale: ChangeScale(step); break;
            case MenuItemId.IntegerScale: ToggleIntegerScale(); break;
            case MenuItemId.Vsync: ToggleVsync(); break;
            case MenuItemId.SmoothBend: ToggleBend(); break;
            case MenuItemId.SmoothMotion:
                { var next = OptionsMenu.Change(MenuItemId.SmoothMotion, _settings, 1); ChangeSetting(next, $"smooth motion: {(next.SmoothMotion ? "on" : "off")}{(_motionOverride != null ? " (AXELAY_MOTION decides this run)" : "")}"); }
                break;
            case MenuItemId.DisplayFilter: CycleFilter(step); break;
            case MenuItemId.Mute:
                ChangeSetting(OptionsMenu.Change(MenuItemId.Mute, _settings, step), _settings.Mute ? "sound on" : "sound muted");
                ApplyAudioSettings();
                break;
            case MenuItemId.Volume:
                ChangeSetting(OptionsMenu.Change(MenuItemId.Volume, _settings, step), "volume");
                ApplyAudioSettings();
                break;
            case MenuItemId.AudioFilter:
                { var next = OptionsMenu.Change(MenuItemId.AudioFilter, _settings, step); ChangeSetting(next, $"audio: {AudioFilters.Label(next.AudioFilter)}"); ApplyAudioSettings(); }
                break;
            case MenuItemId.GameMode: ToggleGameMode(); break;
            case MenuItemId.RebindControls: CloseMenu(); _rebind = 0; _audio?.Freeze(true); _previousPad = GamePad.GetState(PlayerIndex.One); _flash = ""; break;
            case MenuItemId.ResetControls: ResetControls(); break;
        }
    }

    /// <summary>The window's size one step up or down (1x to 8x); in fullscreen it only changes the size the window will have.</summary>
    private void ChangeScale(int step)
    {
        var next = OptionsMenu.Change(MenuItemId.WindowScale, _settings, step);
        int scale = next.WindowScale;
        if (scale == _settings.WindowScale) return;
        ChangeSetting(next, $"window scale {scale}x");
        if (!_graphics.IsFullScreen) { ApplyDisplay(); _pacer.Reset(); }
    }

    private PostFilter? _post;
    private bool _postActive;

    private void CycleFilter(int step)
    {
        var next = OptionsMenu.Change(MenuItemId.DisplayFilter, _settings, step);
        ChangeSetting(next, $"filter: {DisplayFilters.Label(next.Filter)}");
    }

    /// <summary>With a filter on, the scene is drawn into the filter's 4x target instead of the window (Fit then gives that target).</summary>
    private void BeginPost()
    {
        _postActive = false;
        if (_settings.Filter == DisplayFilter.Off || _shot != null) return;
        _post ??= new PostFilter(GraphicsDevice, Path.Combine(AppContext.BaseDirectory, "Post.mgfxo"), Width, Height);
        _post.Begin();
        _postActive = true;
    }

    private void EndPost()
    {
        if (!_postActive) return;
        _postActive = false;
        int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
        _post!.End(_settings.Filter, Fit(w, h), Width, Height);
    }

    private void ToggleBend()
    {
        var next = OptionsMenu.Change(MenuItemId.SmoothBend, _settings, 1);
        bool smooth = next.SmoothBend;
        string note = _renderer is StageRenderer || !_session.ShowsStage ? "" : " (only top-view stages bend)";
        ChangeSetting(next, (smooth ? "bend: smooth" : "bend: original lines") + note);
    }

    private void ToggleIntegerScale()
    {
        var next = OptionsMenu.Change(MenuItemId.IntegerScale, _settings, 1);
        ChangeSetting(next, $"integer scale {(next.IntegerScale ? "on" : "off")}");
    }

    private void ResetControls()
    {
        _controls = ControlMap.Default();
        ChangeSetting(OptionsMenu.Change(MenuItemId.ResetControls, _settings, 1), "controls reset to defaults");
    }

    private void ToggleVsync()
    {
        var next = OptionsMenu.Change(MenuItemId.Vsync, _settings, 1);
        bool on = next.Vsync;
        _graphics.SynchronizeWithVerticalRetrace = on;
        ApplyDisplay();
        _pacer.Reset();
        ChangeSetting(next, on ? "vsync on" : "vsync off (steps by the clock)");
    }

    // AXELAY_RECORD=<folder>: saves the window's picture after each draw (as r<step>.png, at most 2,000), to see transitions frame by frame
    private readonly string? _record = Environment.GetEnvironmentVariable("AXELAY_RECORD");
    private int _recorded;

    // AXELAY_RECORD_FULL=1 with AXELAY_RECORD: full window size instead, every 60th draw, at most 20 (to judge display filters, M11)
    private readonly bool _recordFull = Environment.GetEnvironmentVariable("AXELAY_RECORD_FULL") == "1";
    private int _draws;

    protected override void EndDraw()
    {
        long recordStep = _session?.Steps ?? 0;   // 0 on the first-run screen (M17 step 2)
        if (_record != null && _recordFull)
        {
            if (_draws++ % 60 == 59 && _recorded < 20)
            {
                int fw = GraphicsDevice.PresentationParameters.BackBufferWidth, fh = GraphicsDevice.PresentationParameters.BackBufferHeight;
                var full = new Color[fw * fh];
                GraphicsDevice.GetBackBufferData(full);
                using var ft = new Texture2D(GraphicsDevice, fw, fh);
                ft.SetData(full);
                Directory.CreateDirectory(_record);
                using var ff = File.Create(Path.Combine(_record, $"f{recordStep:D6}-{_recorded++:D4}.png"));
                ft.SaveAsPng(ff, fw, fh);
            }
        }
        else if (_record != null && _recorded < 2000)
        {
            int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
            var data = new Color[w * h];
            GraphicsDevice.GetBackBufferData(data);
            int sw = w / 3, sh = h / 3;   // a third of the size, one pixel in three each way (SaveAsPng's own resize reads with the wrong stride)
            var small = new Color[sw * sh];
            for (int y = 0; y < sh; y++)
                for (int x = 0; x < sw; x++) small[y * sw + x] = data[(y * 3 + 1) * w + x * 3 + 1];
            using var t = new Texture2D(GraphicsDevice, sw, sh);
            t.SetData(small);
            Directory.CreateDirectory(_record);
            using var file = File.Create(Path.Combine(_record, $"r{recordStep:D6}-{_recorded++:D4}.png"));
            t.SaveAsPng(file, sw, sh);
        }
        base.EndDraw();
    }

    private ToastOverlay? _overlay;

    protected override void Draw(GameTime gameTime)
    {
        if (_setup != null)
        {
            GraphicsDevice.Clear(Color.Black);
            _overlay ??= new ToastOverlay(GraphicsDevice);
            _overlay.DrawMenu(_setup.Rows(_clock.Elapsed.TotalSeconds, _setupPad), GraphicsDevice.PresentationParameters.BackBufferWidth,
                GraphicsDevice.PresentationParameters.BackBufferHeight, keepCase: true);   // paths keep their letter case (Linux)
            base.Draw(gameTime);
            return;
        }
        DrawScene(gameTime);
        string text = _rebind >= 0
            ? $"REBIND: PRESS A KEY OR PAD BUTTON FOR {ControlMap.Buttons12[Math.Max(_rebind, 0)]} ({_rebind + 1}/12), D-PAD SKIPS, ESC CANCELS"
            : _flash.Length > 3 && _clock.Elapsed.TotalSeconds <= _flashUntil ? _flash[3..] : "";
        if (_menuOpen && _shot == null)
        {
            _overlay ??= new ToastOverlay(GraphicsDevice);
            _overlay.DrawMenu(MenuRows(), GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight);
            return;
        }
        if (text.Length == 0 || _shot != null) return;
        _overlay ??= new ToastOverlay(GraphicsDevice);
        _overlay.Draw(text, GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight);
    }

    private void DrawScene(GameTime gameTime)
    {
        NewRenderer();
        if (_shot != null)
        {
            _renderer!.Update(_shot.View);
            if (_shot.NativeSize is var (w, h)) { using var native = _renderer.RenderNative(w, h); SavePng(native, _shot.OutputPath); }
            else SavePng(_renderer.RenderReference(), _shot.OutputPath);
            Console.WriteLine($"picture written to {_shot.OutputPath}");
            Exit();
            return;
        }
        _log?.BeginDraw();
        if (_holdFrames > 0 && _session.Flow.StepBlanks)
        {
            GraphicsDevice.Clear(Color.Black);   // the original's forced blank while a screen loads (GameFlow.StepBlanks)
            base.Draw(gameTime);
            _log?.EndDraw();
            return;
        }
        if (!_session.ShowsStage && MenuPicture() is { } menu)
        {
            _menu ??= new MenuRenderer(GraphicsDevice);
            _menu.Update(menu);
            if (_saveShot) { _saveShot = false; SaveReference(_menu.RenderReference()); }
            BeginPost();
            GraphicsDevice.Clear(Color.Black);
            _menu.Draw(Fit(GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight));
            EndPost();
            base.Draw(gameTime);
            _log?.EndDraw();
            return;
        }
        if (_renderer == null || !_session.ShowsStage)
        {
            GraphicsDevice.Clear(Color.Black);   // the screens not drawn yet (the logo, intro, title, set-up, ending: M6 steps 5-7)
            base.Draw(gameTime);
            _log?.EndDraw();
            return;
        }
        var view = _session.View();
        _log?.MarkView();
        _renderer.Update(view, CurrentMotion());
        _log?.MarkUpload();
        if (_saveShot)
        {
            _saveShot = false;
            SaveReference(_renderer.RenderReference());
        }
        BeginPost();
        GraphicsDevice.Clear(Color.Black);
        if (_renderer is StageRenderer top) top.Smooth = _settings.SmoothBend;
        _renderer.Draw(Fit(GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight), _reference);
        if (_session.Flow.Mode == FlowMode.Continue && _session.Flow.Sub == 3)
        {
            // the game over's fade: the stage's colours towards white ($00:A476, $00:D2FF: c x f / 256 + 31 x (1 - f / 256)), white at the
            // stage's brightness laid over its picture
            float alpha = 1 - _session.Flow.ContinueScreen.FadeFactor / 256f, white = view.Brightness / 15f * alpha;
            _menu ??= new MenuRenderer(GraphicsDevice);
            _menu.Cover(Fit(GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight), new Color(white, white, white, alpha));
        }
        if (_session.Flow.Mode == FlowMode.DemoEnd && view.Brightness > 0)
        {
            // the demo's end ($00:AB69): the brightness $1E00 down from the stage's to 0, the picture as play left it
            float alpha = 1 - Math.Clamp(_session.Flow.Brightness / (float)view.Brightness, 0, 1);
            _menu ??= new MenuRenderer(GraphicsDevice);
            _menu.Cover(Fit(GraphicsDevice.PresentationParameters.BackBufferWidth, GraphicsDevice.PresentationParameters.BackBufferHeight), new Color(0, 0, 0, alpha));
        }
        EndPost();
        _log?.MarkCompose();
        base.Draw(gameTime);
        _log?.EndDraw();
    }

    // ---- M16 step 4 (decision 0008): blending the picture between the last two steps ----

    /// <summary>Blend the picture between the last two steps (high-frame-rate motion, the setting <see cref="Settings.SmoothMotion"/>, F1 menu;
    /// AXELAY_MOTION=1 or 0 overrides it for this run). Off: exactly the step's picture. Switching takes effect at once (the views are kept
    /// only while it is on; two steps later it blends).</summary>
    public bool Motion => _motionOverride ?? _settings.SmoothMotion;

    private readonly bool? _motionOverride = Environment.GetEnvironmentVariable("AXELAY_MOTION") switch { "1" => true, "0" => false, _ => null };

    // the views after the last three steps (the third for shots drawn every other step), newest last, with the step and what marks a cut
    private readonly List<(StageFrameView View, long Step, (int Stage, FlowMode Mode, bool Side, bool Water) Cut)> _motionViews = [];
    private int _stepFrames = 1;

    private void KeepMotionView()
    {
        if (!Motion || !_session.ShowsStage) { _motionViews.Clear(); return; }
        var cut = (_session.StageVersion, _session.Flow.Mode, _session.SideView, _session.Run.Water != null);
        if (_motionViews.Count > 0 && _motionViews[^1].Cut != cut) _motionViews.Clear();   // a new stage or run, another view, another flow mode: snap
        _motionViews.Add((_session.View(), _session.Steps, cut));
        if (_motionViews.Count > 3) _motionViews.RemoveAt(0);
    }

    /// <summary>The offsets for this picture: none when off, frozen, right after a cut, or when the kept views are not the newest step's.</summary>
    private ViewMotion CurrentMotion()
    {
        if (!Motion || _paused || _motionViews.Count < 2 || _motionViews[^1].Step != _session.Steps) return ViewMotion.None;
        double fraction = FramePacer.Spread(_pacer.TickFraction, _stepFrames - 1 - _holdFrames, _stepFrames);
        var older = _motionViews.Count >= 3 ? _motionViews[^3].View : (StageFrameView?)null;
        return ViewMotion.Build(older, _motionViews[^2].View, _motionViews[^1].View, fraction);
    }

    private void SaveReference(RenderTarget2D picture)
    {
        var path = Path.Combine(Environment.CurrentDirectory, $"axelay-{DateTime.Now:yyyyMMdd-HHmmss}-step{_session.Steps}.png");
        SavePng(picture, path);
        picture.Dispose();
        _toast = $" - saved {Path.GetFileName(path)}";
    }

    /// <summary>The menu screen the flow shows now, painted (null: none drawn natively yet).</summary>
    private Color[]? MenuPicture()
    {
        var flow = _session.Flow;
        // the weapon select only once its set-up step has run (3/3 or 4/0; it sets the brightness to 0 and fades in): before, the screen is black
        if (!flow.InDemo && (flow.Mode == FlowMode.WeaponSelect && flow.Sub >= 1 || flow.Mode == FlowMode.NewGame && flow.Sub >= 4))
        {
            _weaponPicture ??= new WeaponSelectPicture(_session.Pack);
            _weaponPicture.Paint(flow.WeaponSelect);
            return _weaponPicture.Picture.Texels;
        }
        if (flow.Mode == FlowMode.Continue && flow.Sub >= 4)
        {
            _continuePicture ??= new ContinuePicture(_session.Pack);
            _continuePicture.Paint(flow.ContinueScreen);
            _lastScreen = FlowMode.Continue;
            return _continuePicture.Picture.Texels;
        }
        if (flow.Mode == FlowMode.Title && flow.Title is { } title)
        {
            _titlePicture ??= new TitlePicture(_session.Pack);
            _titlePicture.Paint(title, chosen: false);
            _lastScreen = FlowMode.Title;
            return _titlePicture.Picture.Texels;
        }
        if (flow.Mode == FlowMode.Logo && flow.Sub >= 1 && !flow.StepBlanks)
        {
            _logoPicture ??= new LogoPicture(_session.Pack);
            _logoPicture.Paint(flow.Logo);
            _lastScreen = FlowMode.Logo;
            return _logoPicture.Picture.Texels;
        }
        if (flow.Mode == FlowMode.Options)
        {
            _setupPicture ??= new SetupPicture(_session.Pack);
            _setupPicture.Paint(flow.Setup);
            _lastScreen = FlowMode.Options;
            return _setupPicture.Picture.Texels;
        }
        if (flow.Mode == FlowMode.Ending && flow.Ending is { } ending)
        {
            _endingPicture ??= new IntroPicture(_session.Pack, ending: true);
            _endingPicture.Paint(ending);
            _lastScreen = FlowMode.Ending;
            return _endingPicture.Texels;
        }
        if (flow.Mode == FlowMode.Intro && flow.Intro is { } intro)
        {
            _introPicture ??= new IntroPicture(_session.Pack);
            _introPicture.Paint(intro);
            _lastScreen = FlowMode.Intro;
            return _introPicture.Texels;
        }
        _lastScreen = flow.Mode;
        return null;
    }

    /// <summary>The largest 256x224 area (square pixels) that fits the window, centred; with the integer scale option a whole
    /// multiple (as long as one fits).</summary>
    private Rectangle Fit(int windowWidth, int windowHeight)
    {
        if (_postActive) return _post!.TargetArea;
        double scale = Math.Min(windowWidth / (double)Width, windowHeight / (double)Height);
        if (_settings.IntegerScale && scale >= 1) scale = Math.Floor(scale);
        int w = (int)Math.Round(Width * scale), h = (int)Math.Round(Height * scale);
        return new Rectangle((windowWidth - w) / 2, (windowHeight - h) / 2, w, h);
    }

    private static void SavePng(RenderTarget2D picture, string path)
    {
        using var file = File.Create(path);
        picture.SaveAsPng(file, picture.Width, picture.Height);
    }
}
