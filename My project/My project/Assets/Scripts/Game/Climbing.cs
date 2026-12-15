using UnityEngine;

public enum ClimberKey : byte { None = 0, Left = 1, Right = 2, Super = 3 }

// How a capsule climbs, one tick at a time. The same state and the same key always give the same result,
// on any PC
public static class Climbing
{
    public const int ChargeSteps = 10;       // to charge the super jump: 1 for each right jump in a row...
    const int SeedSteps = 3;                 // ...and 3 for each seed, which a wrong jump does not take away
    const int SuperJumpLeaves = 3;
    const int HitLeaves = 2;                 // lost when a seed hits

    const int JumpTicks = 5;
    const int FallTicks = 7;                 // plus 1 for each leaf lost
    const int SuperJumpTicks = 9;
    const float JumpArc = 0.8f;
    const float SuperJumpArc = 1.6f;

    public static ClimberState Move(ClimberState state, ClimberKey key, Beanstalks stalks, int column)
    {
        if (state.Busy) state.tick++;
        state.stood = state.InTheAir ? 0 : state.level;
        if (state.Busy || key == ClimberKey.None || state.level == Beanstalks.Levels) return state;

        if (key == ClimberKey.Super) return state.charged ? SuperJump(state, stalks, column) : state;
        return Jump(state, key == ClimberKey.Left ? -1 : 1, stalks, column);
    }

    public static ClimberState TakeSeed(ClimberState state)
    {
        state.seedCharge += SeedSteps;
        return CheckCharge(state);
    }

    // Also in the middle of a jump, which is lost
    public static ClimberState Hit(ClimberState state, Beanstalks stalks, int column)
    {
        int target = Mathf.Max(0, state.level - HitLeaves);
        int side = target > 0 ? stalks.Side(target) : state.side;
        state.streak = 0;
        return StartJump(state, ClimberAction.Fall, target, side, FallTicks + HitLeaves, stalks, column);
    }

    // part: of the next tick, from 0 to 1
    public static Vector3 Position(ClimberState state, float part, Beanstalks stalks, int column)
    {
        Vector3 to = stalks.Stand(column, state.level);
        if (!state.InTheAir) return to;

        float t = Mathf.Clamp01((state.tick + part) / state.flight);
        float arc = state.jump == ClimberAction.SuperJump ? SuperJumpArc : JumpArc;
        return Vector3.Lerp(state.from, to, t) + Vector3.up * (4f * t * (1f - t) * arc);
    }

    // The right side climbs one leaf. The wrong one falls to the first leaf below on that side,
    // or to the ground, and breaks the streak
    static ClimberState Jump(ClimberState state, int side, Beanstalks stalks, int column)
    {
        int target = state.level + 1;
        if (stalks.Side(target) == side)
        {
            state.streak++;
            return StartJump(CheckCharge(state), ClimberAction.Jump, target, side, JumpTicks, stalks, column);
        }

        target = state.level;
        while (target > 0 && stalks.Side(target) != side) target--;
        state.streak = 0;
        return StartJump(state, ClimberAction.Fall, target, side, FallTicks + state.level - target, stalks, column);
    }

    static ClimberState SuperJump(ClimberState state, Beanstalks stalks, int column)
    {
        int target = Mathf.Min(state.level + SuperJumpLeaves, Beanstalks.Levels);
        state.charged = false;
        state.streak = 0;
        state.seedCharge = 0;
        return StartJump(state, ClimberAction.SuperJump, target, stalks.Side(target), SuperJumpTicks, stalks, column);
    }

    static ClimberState CheckCharge(ClimberState state)
    {
        if (state.streak + state.seedCharge >= ChargeSteps) state.charged = true;
        return state;
    }

    static ClimberState StartJump(ClimberState state, ClimberAction jump, int target, int side, int flight,
        Beanstalks stalks, int column)
    {
        state.from = Position(state, 0f, stalks, column);
        state.jump = jump;
        state.level = target;
        state.side = side;
        state.tick = 0;
        state.flight = flight;
        return state;
    }
}
