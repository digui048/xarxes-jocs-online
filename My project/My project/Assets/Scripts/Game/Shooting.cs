using System.Collections.Generic;
using UnityEngine;

// Seeds thrown at the rivals. The PC of the shooter and the server look for the target with the same code
public static class Shooting
{
    const float HitRadius = 0.7f;

    // The first rival on the way. The shooter was not seeing them where they are now in the server, so they are
    // put back where they were at the tick that was on its screen. null if there is nobody
    public static NetClimber FirstHit(ShotDTO shot, NetClimber shooter, List<NetClimber> climbers)
    {
        Vector2 direction = new Vector2(shot.dirX, shot.dirY).normalized;
        NetClimber first = null;
        float nearest = float.MaxValue;

        foreach (NetClimber climber in climbers)
        {
            if (climber == shooter) continue;

            Vector2 way = (Vector2)climber.PositionAt(shot.tick) - new Vector2(shot.x, shot.y);
            float along = Vector2.Dot(way, direction);
            if (!(along >= 0f && along < nearest && Vector2.Distance(way, direction * along) <= HitRadius)) continue;

            first = climber;
            nearest = along;
        }
        return first;
    }
}
