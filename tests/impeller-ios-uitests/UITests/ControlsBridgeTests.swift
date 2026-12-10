import XCTest

/// The gallery's Controls page through the accessibility tree: buttons, radio buttons and a text editor (sliders and steppers are adjustable elements, which XCUITest can't drive; VoiceOver's increment is covered on macOS).
final class ControlsBridgeTests: XCTestCase {
    var app: XCUIApplication!

    override func setUpWithError() throws {
        continueAfterFailure = false
        app = XCUIApplication(bundleIdentifier: "org.shiny.impeller.sample")
        app.launchEnvironment["IMPELLER_PAGE"] = "Controls"
        app.launch()
        XCTAssertTrue(app.buttons["Click me!"].waitForExistence(timeout: 15))
    }

    func testRadioSelectionMovesWithTap() throws {
        XCTAssertTrue(app.buttons["Option A"].isSelected)
        app.buttons["Option B"].tap()
        let selected = NSPredicate(format: "isSelected == true")
        expectation(for: selected, evaluatedWith: app.buttons["Option B"])
        waitForExpectations(timeout: 5)
        XCTAssertFalse(app.buttons["Option A"].isSelected)
    }

    func testTypesIntoMultilineEditor() throws {
        let editor = app.textFields["Multi-line text editor..."]
        editor.tap()
        editor.typeText("two words")
        let typed = NSPredicate(format: "value == 'two words'")
        expectation(for: typed, evaluatedWith: editor)
        waitForExpectations(timeout: 5)
    }
}
