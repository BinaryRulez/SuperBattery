import Foundation

/// Interface language. Adding a language = add a case here and a column in `Strings`.
public enum Language: String, CaseIterable {
    case english = "en"
    case french = "fr"

    /// Language of the system (first preferred language), English when unsupported.
    public static func system(preferred: [String] = Locale.preferredLanguages) -> Language {
        for code in preferred {
            let base = code.lowercased().split(separator: "-").first.map(String.init) ?? ""
            if let lang = Language(rawValue: base) { return lang }
        }
        return .english
    }

    /// Name of the language written in that language (shown in the Language menu).
    public var nativeName: String {
        switch self {
        case .english: return "English"
        case .french: return "Français"
        }
    }

    /// Locale used for numbers and dates.
    public var locale: Locale {
        switch self {
        case .english: return Locale(identifier: "en_US")
        case .french: return Locale(identifier: "fr_FR")
        }
    }
}

/// Language preference stored in the settings: follow the system, or a fixed language.
public enum LanguageChoice: Equatable {
    case system
    case fixed(Language)

    public init(storedValue: String?) {
        if let v = storedValue, let lang = Language(rawValue: v) { self = .fixed(lang) } else { self = .system }
    }

    public var storedValue: String? {
        switch self {
        case .system: return nil
        case .fixed(let lang): return lang.rawValue
        }
    }

    public var resolved: Language {
        switch self {
        case .system: return .system()
        case .fixed(let lang): return lang
        }
    }
}
