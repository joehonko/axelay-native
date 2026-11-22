namespace Axelay.Core.Stage;

/// <summary>
/// The game across stage runs: what the original keeps outside a stage and what game over, continue and the stage clear do
/// to it (docs/enemy-findings.md section 14): continues $1E60, the stage $1E62, the score, hi score, extend threshold and
/// lives a new <see cref="StageRun"/> starts with. The screens between runs run in <see cref="Flow.GameFlow"/> (M6 step 3).
/// </summary>
public sealed class GameProgress(int continues, int stageIndex = 0)
{
    /// <summary>Continues left ($1E60; 5 on the stage 1 save state, `7 - 2 x $1E5A` after the title, Hypothesis).</summary>
    public int Continues { get; private set; } = continues;

    /// <summary>The stage ($1E62, 0 = stage 1).</summary>
    public int StageIndex { get; private set; } = stageIndex;

    public uint Score { get; private set; }
    public uint HiScore { get; set; }

    /// <summary>The score as a capture shows it, for a flow started mid-game (picture checks).</summary>
    public void RestoreScore(uint score) => Score = score;
    public uint NextExtend { get; private set; } = 0x3000;
    public ushort Lives { get; private set; } = 3;

    /// <summary>Mode 7 ($00:A375): the continue screen takes one continue as it opens (sub-state 2, $00:A470); the score and hi
    /// score stay on it.</summary>
    public void GameOver(StageRun run)
    {
        EndRun(run);
        TakeContinue();
    }

    /// <summary>The step a run ends in (game over or stage clear): the score, hi score, extend threshold and lives it leaves.</summary>
    public void EndRun(StageRun run) => Keep(run);

    /// <summary>Mode 7 sub-state 2 ($00:A470): the continue screen takes one continue.</summary>
    public void TakeContinue() => Continues--;

    /// <summary>Mode $0B ($00:A987): the next stage.</summary>
    public void NextStage() => StageIndex++;

    /// <summary>After the ending the game goes on at stage 1 of the next loop ($04:9A4A; the level goes up: GameFlow, docs/flow-findings.md
    /// section 10).</summary>
    public void NextLoop() => StageIndex = 0;

    /// <summary>The continues a game starts with: `7 - 2 x $1E5A` ($00:A824; $1E5A = 1 on the captures: 5).</summary>
    public static int StartingContinues(int level) => 7 - 2 * level;

    /// <summary>Start on the continue screen is taken only while continues are left ($00:A7A2; without, the countdown runs out
    /// and the game goes back to the Konami logo, $00:A824).</summary>
    public bool CanContinue => Continues > 0;

    /// <summary>$00:DB44: $0310-$03FF cleared (weapons, rank, the stage-end state), lives 3, score 0, extend threshold $3000; the
    /// hi score stays. Then the weapon select and the same stage from its setup.</summary>
    public void Continue()
    {
        if (!CanContinue) throw new InvalidOperationException("no continues left");
        Score = 0;
        NextExtend = 0x3000;
        Lives = 3;
    }

    /// <summary>Mode $0B ($00:A987, the step after the stage clear): the next stage; score, threshold and lives go on.</summary>
    public void StageClear(StageRun run)
    {
        EndRun(run);
        NextStage();
    }

    /// <summary>What a new run starts with (after its constructor: the ship's spawn drew the lives).</summary>
    public void Start(StageRun run)
    {
        run.StageIndex = StageIndex;
        run.Score.Value = Score;
        run.Score.HiScore = HiScore;
        run.Score.NextExtend = NextExtend;
        run.Ship.Lives = Lives;
        run.Ship.DrawLives();
    }

    /// <summary>A copy (the same game state, changed independently).</summary>
    public GameProgress Copy() => (GameProgress)MemberwiseClone();

    private void Keep(StageRun run)
    {
        Score = run.Score.Value;
        HiScore = run.Score.HiScore;
        NextExtend = run.Score.NextExtend;
        Lives = run.Ship.Lives;
    }
}
