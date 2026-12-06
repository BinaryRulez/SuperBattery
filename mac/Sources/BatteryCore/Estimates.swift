import Foundation

/// Battery-life arithmetic, kept free of hardware access so it can be tested.
public enum Estimates {
    /// Smoothing time constant for the power draw, in seconds (≈15 s to settle).
    public static let smoothingSeconds = 12.0

    /// Exponential smoothing based on the time really elapsed, so the result does not depend
    /// on how often it is called.
    public static func smooth(previous: Double, sample: Double, elapsed: TimeInterval) -> Double {
        let alpha = 1 - exp(-max(elapsed, 0) / smoothingSeconds)
        return previous + alpha * (sample - previous)
    }

    /// Minutes left from the remaining charge (mAh) and the smoothed draw (mA).
    /// Nil while the draw is too small or the result implausible.
    public static func minutesLeft(remainingMah: Double, drawMa: Double) -> Int? {
        guard drawMa > 50 else { return nil }
        let m = Int((remainingMah / drawMa * 60).rounded())
        return (1...6000).contains(m) ? m : nil
    }

    /// Battery-life minutes gained by closing an app, from its share of the CPU.
    /// - Parameters:
    ///   - totalWatts: current power draw of the Mac.
    ///   - minutesLeft: current battery-life estimate.
    ///   - appCPU / totalCPU: CPU used by the app and by all apps (percent of one core).
    public static func gainMinutes(totalWatts p: Double, minutesLeft rem: Int, appCPU: Double, totalCPU: Double) -> Int? {
        guard p > 0.5 else { return nil }
        let attributable = max(p - 3, 0)   // ≈3 W for the screen and the base system
        let appW = attributable * min(appCPU / max(totalCPU, 1), 1)
        guard appW > 0.15, p - appW > 0.5 else { return nil }
        let g = Int(Double(rem) * (p / (p - appW) - 1))
        return g >= 1 ? g : nil
    }

    /// Health: current full-charge capacity as a percentage of the original capacity.
    public static func healthPercent(fullMah: Double, designMah: Double) -> Int? {
        guard fullMah > 0, designMah > 0 else { return nil }
        return Int((fullMah / designMah * 100).rounded())
    }
}
