import Foundation
import IOKit
import IOKit.ps
import BatteryCore

/// One reading of the internal battery.
struct Battery {
    var percent = 0
    var onAC = false
    var charging = false
    var macTimeToEmpty: Int?     // minutes (macOS estimate, averaged)
    var macTimeToFull: Int?      // minutes
    var amperage: Double?        // mA, negative = discharging
    var voltage: Double?         // mV
    var remainingMah: Double?    // mAh left
    var cycles: Int?
    var designMah: Double?       // original capacity (mAh)
    var fullMah: Double?         // current full-charge capacity (mAh)
    var manufactured: Date?      // battery manufacture date
    var operatingHours: Double?  // internal counter: hours since manufacture

    /// Power in watts (positive), from the instantaneous current.
    var instantWatts: Double? {
        guard let a = amperage, let v = voltage, a != 0 else { return nil }
        return abs(a) * v / 1_000_000
    }

    /// Reads the battery. Nil when the Mac has no internal battery.
    static func read() -> Battery? {
        guard var b = readPowerSource() else { return nil }
        readSmartBattery(into: &b)
        return b
    }

    /// Summary published by macOS (IOPowerSources): percentage, power source, macOS estimates.
    private static func readPowerSource() -> Battery? {
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let list = IOPSCopyPowerSourcesList(info)?.takeRetainedValue() as? [CFTypeRef] else { return nil }
        for source in list {
            guard let d = IOPSGetPowerSourceDescription(info, source)?.takeUnretainedValue() as? [String: Any],
                  (d["Type"] as? String) == "InternalBattery" else { continue }
            var b = Battery()
            let cur = (d["Current Capacity"] as? NSNumber)?.intValue ?? 0
            let maxCap = (d["Max Capacity"] as? NSNumber)?.intValue ?? 100
            b.percent = maxCap > 0 ? Int((Double(cur) / Double(maxCap) * 100).rounded()) : cur
            b.onAC = (d["Power Source State"] as? String) == "AC Power"
            b.charging = (d["Is Charging"] as? NSNumber)?.boolValue ?? false
            if let t = (d["Time to Empty"] as? NSNumber)?.intValue, t > 0 { b.macTimeToEmpty = t }
            if let t = (d["Time to Full Charge"] as? NSNumber)?.intValue, t > 0 { b.macTimeToFull = t }
            return b
        }
        return nil
    }

    /// Detailed values from the battery controller (IORegistry "AppleSmartBattery").
    private static func readSmartBattery(into b: inout Battery) {
        let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("AppleSmartBattery"))
        guard service != 0 else { return }
        defer { IOObjectRelease(service) }
        var props: Unmanaged<CFMutableDictionary>?
        guard IORegistryEntryCreateCFProperties(service, &props, kCFAllocatorDefault, 0) == KERN_SUCCESS,
              let d = props?.takeRetainedValue() as? [String: Any] else { return }

        // Some values are in the "BatteryData" sub-dictionary depending on the Mac
        let batteryData = d["BatteryData"] as? [String: Any]
        func signed(_ key: String) -> Double? {
            guard let n = d[key] as? NSNumber else { return nil }
            return Double(Int64(bitPattern: n.uint64Value))
        }
        func positive(_ key: String) -> Double? {
            guard let v = (d[key] as? NSNumber)?.doubleValue ?? (batteryData?[key] as? NSNumber)?.doubleValue,
                  v > 0 else { return nil }
            return v
        }

        b.amperage = signed("InstantAmperage") ?? signed("Amperage")
        b.voltage = (d["Voltage"] as? NSNumber)?.doubleValue
        if let raw = (d["AppleRawCurrentCapacity"] as? NSNumber)?.doubleValue, raw > 0 {
            b.remainingMah = raw
        } else if let c = (d["CurrentCapacity"] as? NSNumber)?.doubleValue, c > 100 {
            b.remainingMah = c
        }
        b.cycles = (d["CycleCount"] as? NSNumber)?.intValue

        // Health
        b.designMah = positive("DesignCapacity")
        if let raw = positive("AppleRawMaxCapacity") {
            b.fullMah = raw
        } else if let m = positive("MaxCapacity"), m > 100 {   // older Intel Macs: already in mAh
            b.fullMah = m
        } else {
            b.fullMah = positive("NominalChargeCapacity")
        }

        // Age
        if let life = batteryData?["LifetimeData"] as? [String: Any],
           let h = (life["TotalOperatingTime"] as? NSNumber)?.doubleValue, h > 0 {
            b.operatingHours = h
        }
        let rawDate = (batteryData?["ManufactureDate"] as? NSNumber) ?? (d["ManufactureDate"] as? NSNumber)
        if let raw = rawDate?.uint64Value {
            b.manufactured = decodeManufactureDate(raw, operatingHours: b.operatingHours)
        }
    }
}
