import Foundation

/// Decodes the battery manufacture date stored by macOS (IORegistry, `AppleSmartBattery`).
///
/// Two formats exist:
/// - Old (Intel Macs, macOS ≤ 10.15): a 16-bit "Smart Battery" bit field,
///   `day | month << 5 | (year - 1980) << 9`.
/// - Recent (`BatteryData.ManufactureDate`): six ASCII digits stored in reverse byte order
///   (little-endian) inside an integer, e.g. 56290649911603 → "311023". They read YY MM DD,
///   where YY counts years since 1992. Some tools read them DD MM YY instead, so when the
///   battery's operating-hours counter is available, the reading that best matches it wins.
///
/// - Parameters:
///   - raw: value of the `ManufactureDate` key.
///   - operatingHours: `BatteryData.LifetimeData.TotalOperatingTime` (hours since manufacture), if any.
///   - now: current date (injectable for tests).
public func decodeManufactureDate(_ raw: UInt64, operatingHours: Double? = nil, now: Date = Date()) -> Date? {
    var cal = Calendar(identifier: .gregorian)
    cal.timeZone = TimeZone(identifier: "UTC") ?? .current

    func make(_ y: Int, _ m: Int, _ d: Int) -> Date? {
        guard y >= 2000, (1...12).contains(m), (1...31).contains(d),
              let date = cal.date(from: DateComponents(year: y, month: m, day: d)),
              cal.component(.day, from: date) == d,   // rejects e.g. February 31
              date <= now else { return nil }
        return date
    }

    if raw > 0 && raw < 0x10000 {
        return make(1980 + Int(raw >> 9), Int((raw >> 5) & 0xF), Int(raw & 0x1F))
    }
    guard raw >> 48 == 0 else { return nil }
    var digits: [Int] = []
    for i in 0..<6 {
        let c = Int((raw >> UInt64(8 * i)) & 0xFF)
        guard (48...57).contains(c) else { return nil }
        digits.append(c - 48)
    }
    let p1 = digits[0] * 10 + digits[1]
    let p2 = digits[2] * 10 + digits[3]
    let p3 = digits[4] * 10 + digits[5]
    let candidates = [make(1992 + p1, p2, p3), make(2000 + p3, p2, p1)].compactMap { $0 }
    guard let hours = operatingHours, hours > 0 else { return candidates.first }
    func gap(_ d: Date) -> Double { abs(now.timeIntervalSince(d) / 3600 - hours) }
    return candidates.min { gap($0) < gap($1) }
}
