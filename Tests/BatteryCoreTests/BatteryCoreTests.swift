import XCTest
@testable import BatteryCore

final class ManufactureDateTests: XCTestCase {
    private func day(_ y: Int, _ m: Int, _ d: Int) -> Date {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(identifier: "UTC")!
        return cal.date(from: DateComponents(year: y, month: m, day: d))!
    }

    private func now(_ y: Int, _ m: Int, _ d: Int) -> Date { day(y, m, d) }

    // Values published by real Macs (see README, "How it works")

    func testOldSmartBatteryFormat() {
        XCTAssertEqual(decodeManufactureDate(17685, now: now(2017, 4, 26)), day(2014, 8, 21))
    }

    func testAsciiFormatMatchesOperatingHours() {
        // Intel MacBook Air: 54 052 operating hours on 2025-01-10 ⇒ made 2018-11-11
        XCTAssertEqual(decodeManufactureDate(54087348467250, operatingHours: 54052, now: now(2025, 1, 10)),
                       day(2018, 11, 11))
    }

    func testAsciiFormatWithoutHours() {
        // M1 MacBook Air (released November 2020)
        XCTAssertEqual(decodeManufactureDate(60680123267122, now: now(2020, 12, 28)), day(2020, 11, 7))
        // 15" MacBook Pro 2018
        XCTAssertEqual(decodeManufactureDate(54091727255090, now: now(2020, 9, 1)), day(2018, 6, 21))
    }

    func testRejectsGarbage() {
        XCTAssertNil(decodeManufactureDate(0))
        XCTAssertNil(decodeManufactureDate(UInt64.max))
        XCTAssertNil(decodeManufactureDate(0x4142_4344_4546))   // letters, not digits
    }

    func testRejectsFutureDates() {
        XCTAssertNil(decodeManufactureDate(17685, now: now(2010, 1, 1)))
    }
}

final class SemanticVersionTests: XCTestCase {
    func testParsing() {
        XCTAssertEqual(SemanticVersion("1.2.3")?.description, "1.2.3")
        XCTAssertEqual(SemanticVersion("v1.2")?.description, "1.2.0")
        XCTAssertEqual(SemanticVersion("1.4.0-beta")?.description, "1.4.0")
        XCTAssertNil(SemanticVersion("abc"))
        XCTAssertNil(SemanticVersion("1..2"))
        XCTAssertNil(SemanticVersion(""))
    }

    func testOrdering() {
        XCTAssertLessThan(SemanticVersion("1.0.0")!, SemanticVersion("1.0.1")!)
        XCTAssertLessThan(SemanticVersion("1.9.9")!, SemanticVersion("1.10.0")!)
        XCTAssertFalse(SemanticVersion("2.0.0")! < SemanticVersion("1.99.99")!)
    }
}

final class EstimatesTests: XCTestCase {
    func testMinutesLeft() {
        XCTAssertEqual(Estimates.minutesLeft(remainingMah: 3000, drawMa: 1000), 180)
        XCTAssertNil(Estimates.minutesLeft(remainingMah: 3000, drawMa: 10))
    }

    func testSmoothingDoesNotDependOnCallRate() {
        var a = 1000.0
        for _ in 0..<12 { a = Estimates.smooth(previous: a, sample: 2000, elapsed: 1) }
        let b = Estimates.smooth(previous: 1000, sample: 2000, elapsed: 12)
        XCTAssertEqual(a, b, accuracy: 0.001)
    }

    func testHealth() {
        XCTAssertEqual(Estimates.healthPercent(fullMah: 4957, designMah: 6075), 82)
        XCTAssertNil(Estimates.healthPercent(fullMah: 4957, designMah: 0))
    }

    func testGain() {
        // 13 W, 3 h left, one app using all the CPU: closing it saves about 10 W
        let g = Estimates.gainMinutes(totalWatts: 13, minutesLeft: 180, appCPU: 100, totalCPU: 100)
        XCTAssertNotNil(g)
        XCTAssertGreaterThan(g!, 300)
        XCTAssertNil(Estimates.gainMinutes(totalWatts: 0.2, minutesLeft: 180, appCPU: 100, totalCPU: 100))
    }
}

final class LanguageTests: XCTestCase {
    func testSystemLanguage() {
        XCTAssertEqual(Language.system(preferred: ["fr-FR", "en-US"]), .french)
        XCTAssertEqual(Language.system(preferred: ["fr-CA"]), .french)
        XCTAssertEqual(Language.system(preferred: ["de-DE", "fr-FR"]), .french)
        XCTAssertEqual(Language.system(preferred: ["de-DE"]), .english)
        XCTAssertEqual(Language.system(preferred: []), .english)
    }

    func testChoiceRoundTrip() {
        XCTAssertEqual(LanguageChoice(storedValue: nil), .system)
        XCTAssertEqual(LanguageChoice(storedValue: "fr"), .fixed(.french))
        XCTAssertEqual(LanguageChoice(storedValue: "xx"), .system)
        XCTAssertEqual(LanguageChoice.fixed(.english).storedValue, "en")
    }

    func testFormatting() {
        let en = Strings(.english), fr = Strings(.french)
        XCTAssertEqual(en.percent(80), "80%")
        XCTAssertEqual(fr.percent(80), "80 %")
        XCTAssertEqual(en.watts(7.24), "7.2 W")
        XCTAssertEqual(fr.watts(7.24), "7,2 W")
        XCTAssertEqual(en.hoursMinutes(125), "2h05")
        XCTAssertEqual(fr.duration(12), "12 min")
        XCTAssertEqual(en.age(years: 2, months: 3), "2 years and 3 months")
        XCTAssertEqual(fr.age(years: 1, months: 0), "1 an")
        XCTAssertEqual(fr.age(years: 0, months: 0), "moins d'un mois")
    }

    func testEveryTextIsTranslated() {
        // A few spot checks that French really differs from English
        let en = Strings(.english), fr = Strings(.french)
        XCTAssertNotEqual(en.quit, fr.quit)
        XCTAssertNotEqual(en.uninstall, fr.uninstall)
        XCTAssertNotEqual(en.language, fr.language)
        XCTAssertNotEqual(en.hungryHeader, fr.hungryHeader)
    }
}
