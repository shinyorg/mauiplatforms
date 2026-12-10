import XCTest

/// Drives the Impeller gallery's Accessibility page through the accessibility tree only: every query below resolves
/// against the UIAccessibility elements the Impeller iOS host builds over its drawn scene.
final class AccessibilityBridgeTests: XCTestCase {
    var app: XCUIApplication!

    override func setUpWithError() throws {
        continueAfterFailure = false
        app = XCUIApplication(bundleIdentifier: "org.shiny.impeller.sample")
        app.launchEnvironment["IMPELLER_PAGE"] = "Accessibility"
        app.launch()
        XCTAssertTrue(app.buttons["Toggle heading"].waitForExistence(timeout: 15), "the page's button is in the tree")
    }

    func testReadsLabelsAndRoles() throws {
        let price = app.staticTexts["a11y-price"]
        XCTAssertTrue(price.exists)
        XCTAssertEqual(price.label, "4 dollars 99 per month", "a label reads its SemanticProperties.Description")
        XCTAssertEqual(app.buttons["a11y-close"].label, "Close")
        XCTAssertEqual(app.images["a11y-bot"].label, "The .NET bot waving")
        XCTAssertTrue(app.textFields["a11y-name"].exists)
        XCTAssertEqual(app.textFields["a11y-email"].label, "Email address", "LabeledBy names the entry")
        XCTAssertFalse(app.staticTexts["★ ★ ★"].exists, "IsInAccessibleTree=false hides a view")
        XCTAssertFalse(app.buttons["Hidden button"].exists, "ExcludedWithChildren hides a subtree")
        let frame = app.buttons["Toggle heading"].frame
        XCTAssertGreaterThan(frame.width, 100)
        XCTAssertGreaterThan(frame.height, 20)
    }

    func testTapsButtonFoundByLabel() throws {
        // A heading reads as "Other" (header trait); toggling it off makes it plain static text.
        XCTAssertFalse(app.staticTexts["a11y-heading"].exists)
        app.buttons["Toggle heading"].tap()
        XCTAssertTrue(app.staticTexts["a11y-heading"].waitForExistence(timeout: 5), "the button's Clicked handler ran")
    }

    func testTogglesSwitch() throws {
        let wifi = app.switches["a11y-wifi"]
        XCTAssertEqual(wifi.value as? String, "0")
        wifi.tap()
        let on = NSPredicate(format: "value == '1'")
        expectation(for: on, evaluatedWith: wifi)
        waitForExpectations(timeout: 5)
    }

    func testTypesIntoEntry() throws {
        let field = app.textFields["a11y-name"]
        field.tap()
        field.typeText("Jane Doe")
        let typed = NSPredicate(format: "value == 'Jane Doe'")
        expectation(for: typed, evaluatedWith: field)
        waitForExpectations(timeout: 5)
    }

    func testOffscreenButtonScrollsIntoViewAndActs() throws {
        let include = app.buttons["Include the hidden row"]
        XCTAssertTrue(include.exists, "content scrolled out of view is still in the tree")
        include.tap()
        XCTAssertTrue(app.buttons["Hidden button"].waitForExistence(timeout: 5), "the excluded row is included now")
        XCTAssertTrue(app.buttons["Exclude the row again"].exists)
    }
}
