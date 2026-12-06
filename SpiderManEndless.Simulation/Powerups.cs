using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SpiderManEndless.Simulation
{
public enum PowerUpType
{
    WebFists,
    Shield,
    WebShooters,
    Magnet

}

public static class Powerups
    {
        public const float spawnChance = .2f;

        public const float powerupTime = 7;

        public const float gracePeriod = 1;
    }
}