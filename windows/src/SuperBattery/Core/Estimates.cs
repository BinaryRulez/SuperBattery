using System;

namespace SuperBattery.Core
{
    /// <summary>Battery-life arithmetic, free of hardware access so --selftest can check it. Same rules as the Mac version.</summary>
    internal static class Estimates
    {
        /// <summary>Smoothing time constant for the power draw, in seconds (≈15 s to settle).</summary>
        public const double SmoothingSeconds = 12.0;

        /// <summary>Sustained CPU (% of one core) above which an app is considered power-hungry.</summary>
        public const double HogThreshold = 60.0;

        /// <summary>Exponential smoothing based on the time really elapsed, so the result does not depend on how often it is called.</summary>
        public static double Smooth(double previous, double sample, double elapsedSeconds)
        {
            var alpha = 1 - Math.Exp(-Math.Max(elapsedSeconds, 0) / SmoothingSeconds);
            return previous + alpha * (sample - previous);
        }

        /// <summary>Minutes left from the remaining energy (mWh) and the smoothed draw (mW). Null while the draw is too small or the result implausible.</summary>
        public static int? MinutesLeft(double remainingMwh, double drawMw)
        {
            if (drawMw <= 300 || remainingMwh <= 0) return null;
            var m = (int)Math.Round(remainingMwh / drawMw * 60);
            return m >= 1 && m <= 6000 ? m : (int?)null;
        }

        /// <summary>Minutes until full, from the missing energy (mWh) and the charging power (mW).</summary>
        public static int? MinutesToFull(double remainingMwh, double fullMwh, double chargeMw)
        {
            if (chargeMw <= 300 || fullMwh <= 0 || remainingMwh >= fullMwh) return null;
            var m = (int)Math.Round((fullMwh - remainingMwh) / chargeMw * 60);
            return m >= 1 && m <= 6000 ? m : (int?)null;
        }

        /// <summary>
        /// Battery-life minutes gained by closing an app, from its share of the CPU.
        /// totalWatts: current power draw; minutesLeft: current estimate; appCpu / totalCpu: percent of one core.
        /// </summary>
        public static int? GainMinutes(double totalWatts, int minutesLeft, double appCpu, double totalCpu)
        {
            var p = totalWatts;
            if (p <= 0.5) return null;
            var attributable = Math.Max(p - 3, 0);   // ≈3 W for the screen and the base system
            var appW = attributable * Math.Min(appCpu / Math.Max(totalCpu, 1), 1);
            if (appW <= 0.15 || p - appW <= 0.5) return null;
            var g = (int)(minutesLeft * (p / (p - appW) - 1));
            return g >= 1 ? g : (int?)null;
        }

        /// <summary>Health: current full-charge capacity as a percentage of the original capacity.</summary>
        public static int? HealthPercent(double fullMwh, double designMwh)
        {
            if (fullMwh <= 0 || designMwh <= 0) return null;
            return (int)Math.Round(fullMwh / designMwh * 100);
        }

        /// <summary>Whole years and months between two dates.</summary>
        public static void Age(DateTime from, DateTime to, out int years, out int months)
        {
            var total = (to.Year - from.Year) * 12 + to.Month - from.Month;
            if (to.Day < from.Day) total--;
            total = Math.Max(total, 0);
            years = total / 12;
            months = total % 12;
        }

        /// <summary>Validates a manufacture date reported by the battery driver (many report zeros or garbage).</summary>
        public static DateTime? ManufactureDate(int year, int month, int day, DateTime now)
        {
            if (year < 100) year += 2000;   // some firmwares report two digits
            if (year < 2000 || year > now.Year || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
            var d = new DateTime(year, month, day);
            return d <= now ? d : (DateTime?)null;
        }
    }
}
