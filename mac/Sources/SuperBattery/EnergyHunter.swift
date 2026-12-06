import Darwin
import Foundation

/// CPU used by an app (all its processes together).
struct AppUsage {
    let name: String
    let bundlePath: String?
    var cpu: Double   // % of one core, like Activity Monitor
}

/// Finds the apps that use the most CPU, hence the most battery.
final class EnergyHunter {
    private var lastCPU: [pid_t: UInt64] = [:]
    private var lastSample: UInt64 = 0
    private var smoothed: [String: AppUsage] = [:]
    private(set) var totalCPU: Double = 0
    private let numer: UInt64
    private let denom: UInt64
    private let me = getpid()

    init() {
        var tb = mach_timebase_info_data_t()
        mach_timebase_info(&tb)
        numer = UInt64(tb.numer)
        denom = UInt64(max(tb.denom, 1))
    }

    /// Name used for Safari's web content processes (translated when displayed).
    static let webPagesName = "Safari (web pages)"

    /// Groups helper processes under their app (e.g. every "Chrome Helper" → Google Chrome).
    static func group(_ path: String) -> (name: String, bundle: String?) {
        if let r = path.range(of: ".app/") {
            let bundle = String(path[..<r.lowerBound]) + ".app"
            let name = ((bundle as NSString).lastPathComponent as NSString).deletingPathExtension
            return (name, bundle)
        }
        if path.contains("WebKit.framework") { return (webPagesName, nil) }
        return ((path as NSString).lastPathComponent, nil)
    }

    /// Takes a new measurement. Call it at a regular interval (every few seconds).
    func sample() {
        let now = DispatchTime.now().uptimeNanoseconds
        let cap = proc_listallpids(nil, 0)
        guard cap > 0 else { return }
        var pids = [pid_t](repeating: 0, count: Int(cap) + 64)
        let n = Int(proc_listallpids(&pids, Int32(pids.count * MemoryLayout<pid_t>.size)))
        var cpuNow: [pid_t: UInt64] = [:]
        var deltas: [String: (Double, String?)] = [:]
        var pathBuf = [CChar](repeating: 0, count: 4096)

        for pid in pids.prefix(max(0, min(n, pids.count))) where pid > 0 && pid != me {
            var info = rusage_info_v2()
            let ok = withUnsafeMutablePointer(to: &info) { ptr in
                ptr.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) {
                    proc_pid_rusage(pid, RUSAGE_INFO_V2, $0)
                }
            }
            guard ok == 0 else { continue }
            let ns = (info.ri_user_time &+ info.ri_system_time) &* numer / denom
            cpuNow[pid] = ns
            guard lastSample > 0, let prev = lastCPU[pid], ns > prev else { continue }
            guard proc_pidpath(pid, &pathBuf, UInt32(pathBuf.count)) > 0 else { continue }
            let (name, bundle) = EnergyHunter.group(String(cString: pathBuf))
            let d = Double(ns - prev)
            deltas[name] = ((deltas[name]?.0 ?? 0) + d, bundle ?? deltas[name]?.1)
        }

        if lastSample > 0, now > lastSample {
            let elapsed = Double(now - lastSample)
            var next: [String: AppUsage] = [:]
            var total = 0.0
            for k in Set(deltas.keys).union(smoothed.keys) {
                let pct = (deltas[k]?.0 ?? 0) / elapsed * 100
                let old = smoothed[k]?.cpu ?? pct
                let v = old + 0.5 * (pct - old)
                if v >= 0.5 {
                    next[k] = AppUsage(name: k, bundlePath: deltas[k]?.1 ?? smoothed[k]?.bundlePath, cpu: v)
                    total += v
                }
            }
            smoothed = next
            totalCPU = total
        }
        lastCPU = cpuNow
        lastSample = now
    }

    /// The `n` apps using the most CPU (at least 1 %).
    func top(_ n: Int) -> [AppUsage] {
        Array(smoothed.values.filter { $0.cpu >= 1 }.sorted { $0.cpu > $1.cpu }.prefix(n))
    }

    func usage(_ name: String) -> AppUsage? { smoothed[name] }
}
