import XCTest

/// The Impeller iOS host's UITextInput, through the system keyboard: autocorrection and capitalization (the keyboard reads
/// the text before the caret and replaces words in it), and marked text (an input method composing text in place).
/// The Japanese test needs a simulator whose only keyboard is Japanese Romaji; run it with
/// `TEST_RUNNER_IMPELLER_KEYBOARD=ja` (xcodebuild passes TEST_RUNNER_-prefixed variables to the tests).
final class TextInputTests: XCTestCase {
    var app: XCUIApplication!

    override func setUpWithError() throws {
        continueAfterFailure = false
        app = XCUIApplication(bundleIdentifier: "org.shiny.impeller.sample")
        app.launchEnvironment["IMPELLER_PAGE"] = "Accessibility"
        app.launch()
        XCTAssertTrue(app.textFields["a11y-name"].waitForExistence(timeout: 15))
    }

    var japanese: Bool { ProcessInfo.processInfo.environment["IMPELLER_KEYBOARD"] == "ja" }

    /// Taps a letter key in whichever case the keyboard shows it (it shows capitals while shifted).
    func tapLetter(_ letter: String) {
        let lower = app.keyboards.keys[letter.lowercased()]
        if lower.exists {
            lower.tap()
        } else {
            app.keyboards.keys[letter.uppercased()].tap()
        }
    }

    func waitForValue(_ field: XCUIElement, _ value: String, timeout: TimeInterval = 5) {
        let predicate = NSPredicate(format: "value == %@", value)
        expectation(for: predicate, evaluatedWith: field)
        waitForExpectations(timeout: timeout)
    }

    /// Tapping the keyboard's own keys (not typeText): the shift UIKit sets at the start of a sentence comes from
    /// reading the text before the caret, which a plain UIKeyInput never offered.
    func testCapitalizesStartOfSentence() throws {
        try XCTSkipIf(japanese)
        let field = app.textFields["a11y-name"]
        field.tap()
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        XCTAssertTrue(app.keyboards.keys["H"].waitForExistence(timeout: 5), "the keyboard is shifted at the start of the field")
        for key in ["h", "i"] {
            tapLetter(key)
        }
        let typed = field.value as? String ?? ""
        XCTAssertEqual(typed, "Hi", "the first letter of the field was shifted")
    }

    /// A misspelled word is corrected when the space after it is typed: UIKit replaces the word through
    /// replaceRange:withText: (or deletes and retypes it).
    func testAutocorrectsMisspelledWord() throws {
        try XCTSkipIf(japanese)
        let field = app.textFields["a11y-name"]
        field.tap()
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        for key in ["t", "h", "e", "y", "r", "e"] {
            tapLetter(key)
        }
        app.keyboards.keys["space"].tap()
        // "theyre" is corrected to "they're" on an English keyboard.
        waitForValue(field, "They’re ")
    }

    /// Romaji typed on the Japanese keyboard composes kana as marked text: the field keeps its committed text until the
    /// composition is confirmed, then holds the kana (a UIKeyInput-only responder got the raw letters instead).
    func testComposesJapaneseAsMarkedText() throws {
        try XCTSkipUnless(japanese, "needs a Japanese Romaji keyboard (TEST_RUNNER_IMPELLER_KEYBOARD=ja)")
        let field = app.textFields["a11y-name"]
        field.tap()
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        // The soft keyboard's own keys: typeText goes around the input method.
        for key in ["n", "i", "h", "o", "n", "n"] {
            tapLetter(key)
        }
        // Still composing: nothing committed yet.
        XCTAssertEqual(field.value as? String ?? "", "", "the composition isn't committed text")
        let composing = XCTAttachment(screenshot: app.screenshot())
        composing.name = "composing"
        composing.lifetime = .keepAlways
        add(composing)
        // The return key confirms the composition (確定 on the Japanese keyboard).
        app.keyboards.buttons.element(boundBy: app.keyboards.buttons.count - 1).tap()
        waitForValue(field, "にほん")
    }

    /// Picking a conversion from the candidate bar replaces the kana with kanji and commits it.
    func testPicksKanjiCandidate() throws {
        try XCTSkipUnless(japanese, "needs a Japanese Romaji keyboard (TEST_RUNNER_IMPELLER_KEYBOARD=ja)")
        let field = app.textFields["a11y-name"]
        field.tap()
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        for key in ["n", "i", "h", "o", "n", "n"] {
            tapLetter(key)
        }
        let candidate = app.descendants(matching: .any).matching(NSPredicate(format: "label == '日本'")).firstMatch
        XCTAssertTrue(candidate.waitForExistence(timeout: 5), "the candidate bar offers 日本")
        candidate.tap()
        waitForValue(field, "日本")
    }

    /// Typing replaces a selection made with the edit menu's Select All, and the keyboard then sees the new text.
    func testTypingReplacesSelection() throws {
        try XCTSkipIf(japanese)
        let field = app.textFields["a11y-name"]
        field.tap()
        field.typeText("old text")
        waitForValue(field, "old text")
        field.press(forDuration: 0.8)
        let selectAll = app.menuItems["Select All"]
        XCTAssertTrue(selectAll.waitForExistence(timeout: 5))
        selectAll.tap()
        field.typeText("new")
        waitForValue(field, "new")
    }
}
