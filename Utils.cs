using System;

namespace CreCraftStudios.HunterReborn.Launcher
{
    internal class Utils
    {
        public static DateTimeOffset MinDateTimeOffset(DateTimeOffset a, DateTimeOffset b)
        {
            return a < b ? a : b;
        }
    }
}