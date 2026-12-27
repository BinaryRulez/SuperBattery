import CryptoKit
import Foundation
import BatteryCore

/// Updates from the GitHub releases of `AppInfo.repository`.
/// A release must contain `SuperBattery.zip` (the .app) and may contain `SHA256SUMS.txt`.
final class Updater {
    struct Release {
        let version: SemanticVersion
        let zipURL: URL
        let checksumsURL: URL?
    }

    enum UpdateError: LocalizedError {
        case badResponse(String)
        case checksumMismatch
        case badArchive
        /// The release or its file is gone.
        case withdrawn

        var errorDescription: String? {
            switch self {
            case .badResponse(let s): return s
            case .checksumMismatch: return "The downloaded file is damaged (SHA-256 mismatch)."
            case .badArchive: return "The downloaded archive does not contain SuperBattery.app."
            case .withdrawn: return "The update no longer exists."
            }
        }
    }

    static let assetName = "SuperBattery.zip"
    static let checksumsName = "SHA256SUMS.txt"

    /// Newer release found by the last check, if any.
    private(set) var available: Release?
    private let session: URLSession

    init() {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 30
        session = URLSession(configuration: config)
    }

    private var current: SemanticVersion { SemanticVersion(AppInfo.version) ?? SemanticVersion(0, 0, 0) }

    // MARK: - Check

    /// Asks GitHub for the latest release. Calls back on the main thread with the newer
    /// release, or nil when already up to date.
    func check(completion: @escaping (Result<Release?, Error>) -> Void) {
        let url = URL(string: "https://api.github.com/repos/\(AppInfo.repository)/releases/latest")!
        var req = URLRequest(url: url)
        req.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        req.setValue("\(AppInfo.name)/\(AppInfo.version)", forHTTPHeaderField: "User-Agent")
        session.dataTask(with: req) { [weak self] data, response, error in
            let result: Result<Release?, Error>
            if let error = error {
                result = .failure(error)
            } else {
                result = Result { try Updater.parse(data: data, response: response) }
            }
            DispatchQueue.main.async {
                guard let self = self else { return }
                if case .success(let release) = result {
                    self.available = release.flatMap { $0.version > self.current ? $0 : nil }
                    completion(.success(self.available))
                } else {
                    completion(result)
                }
            }
        }.resume()
    }

    private static func parse(data: Data?, response: URLResponse?) throws -> Release? {
        let status = (response as? HTTPURLResponse)?.statusCode ?? 0
        if status == 404 { return nil }   // no release published yet
        guard status == 200, let data = data,
              let json = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw UpdateError.badResponse("GitHub answered HTTP \(status).")
        }
        guard let tag = json["tag_name"] as? String, let version = SemanticVersion(tag) else {
            throw UpdateError.badResponse("Unexpected release tag.")
        }
        let assets = json["assets"] as? [[String: Any]] ?? []
        func asset(_ name: String) -> URL? {
            assets.first { ($0["name"] as? String) == name }
                .flatMap { $0["browser_download_url"] as? String }
                .flatMap(URL.init(string:))
        }
        guard let zip = asset(assetName) else { return nil }   // release without the app
        return Release(version: version, zipURL: zip, checksumsURL: asset(checksumsName))
    }

    /// The offered release turned out to be gone: the menu stops offering it.
    func forgetAvailable() { available = nil }

    // MARK: - Install

    /// Downloads and checks the release, then hands over to a small shell script that waits for
    /// this process to quit, swaps the app in ~/Applications and starts the new version.
    /// On success the caller must quit the app (without removing the startup entry).
    func install(_ release: Release, completion: @escaping (Error?) -> Void) {
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                try self.prepareAndHandOver(release)
                DispatchQueue.main.async { completion(nil) }
            } catch {
                DispatchQueue.main.async { completion(error) }
            }
        }
    }

    private func prepareAndHandOver(_ release: Release) throws {
        let fm = FileManager.default
        let work = fm.temporaryDirectory.appendingPathComponent("SuperBattery-update-\(UUID().uuidString)", isDirectory: true)
        try fm.createDirectory(at: work, withIntermediateDirectories: true)

        let zipData = try download(release.zipURL)
        if let sumsURL = release.checksumsURL {
            let sumsData = try download(sumsURL)
            let actual = SHA256.hash(data: zipData).map { byte in String(format: "%02x", byte) }.joined()
            var expected: String?
            // Lines look like "<sha256>  SuperBattery.zip"
            for line in String(decoding: sumsData, as: UTF8.self).split(whereSeparator: \.isNewline) {
                let fields = line.split(whereSeparator: \.isWhitespace).map { field in String(field) }
                if fields.count >= 2, let name = fields.last, name.hasSuffix(Updater.assetName) {
                    expected = fields[0].lowercased()
                }
            }
            if let expected = expected, expected != actual { throw UpdateError.checksumMismatch }
        }
        let zip = work.appendingPathComponent(Updater.assetName)
        try zipData.write(to: zip)

        let unpacked = work.appendingPathComponent("unpacked", isDirectory: true)
        guard Installer.run("/usr/bin/ditto", ["-x", "-k", zip.path, unpacked.path]) == 0 else {
            throw UpdateError.badArchive
        }
        let newApp = unpacked.appendingPathComponent("\(AppInfo.name).app", isDirectory: true)
        guard fm.fileExists(atPath: newApp.appendingPathComponent("Contents/Info.plist").path) else {
            throw UpdateError.badArchive
        }
        Installer.removeQuarantine(newApp)

        let script = """
        while kill -0 "$1" 2>/dev/null; do sleep 0.2; done
        mkdir -p "$(dirname "$3")"
        rm -rf "$3" && mv "$2" "$3" && open "$3"
        rm -rf "$4"
        """
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", script, "sh", "\(getpid())", newApp.path, AppInfo.installURL.path, work.path]
        try p.run()   // keeps running after this app quits
    }

    private func download(_ url: URL) throws -> Data {
        var req = URLRequest(url: url)
        req.setValue("\(AppInfo.name)/\(AppInfo.version)", forHTTPHeaderField: "User-Agent")
        let sem = DispatchSemaphore(value: 0)
        var out: Result<Data, Error> = .failure(UpdateError.badResponse("No response."))
        session.dataTask(with: req) { data, response, error in
            let status = (response as? HTTPURLResponse)?.statusCode ?? 0
            if let error = error {
                out = .failure(error)
            } else if status == 200, let data = data {
                out = .success(data)
            } else if status == 404 {
                out = .failure(UpdateError.withdrawn)
            } else {
                out = .failure(UpdateError.badResponse("Download failed (HTTP \(status))."))
            }
            sem.signal()
        }.resume()
        sem.wait()
        return try out.get()
    }
}
