import XCTest

/// The accessibility conformance page (IMPELLER_START_PAGE=conformance) through the accessibility tree: what the core's
/// new semantics look like to VoiceOver and XCUITest on the (still flat) iOS bridge.
final class ConformanceBridgeTests: XCTestCase {
    var app: XCUIApplication!

    override func setUpWithError() throws {
        continueAfterFailure = false
        app = XCUIApplication(bundleIdentifier: "org.shiny.impeller.sample")
        app.launchEnvironment["IMPELLER_START_PAGE"] = "conformance"
        app.launch()
        XCTAssertTrue(app.buttons["conf-button"].waitForExistence(timeout: 15))
    }

    func testRolesNamesAndStates() throws {
        XCTAssertTrue(app.descendants(matching: .any)["conf-h1"].exists)
        XCTAssertEqual(app.buttons["conf-picker"].label, "Plan")
        XCTAssertEqual(app.buttons["conf-picker"].value as? String, "Pro")
        XCTAssertEqual(app.switches["conf-switch"].value as? String, "0")
        XCTAssertTrue(app.buttons["conf-radio-medium"].isSelected)
        XCTAssertFalse(app.buttons["conf-disabled"].isEnabled)
        XCTAssertEqual(app.textFields["conf-email"].label, "Email address")
        // Hidden, excluded and decorative views are not elements.
        XCTAssertFalse(app.descendants(matching: .any)["conf-hidden"].exists)
        XCTAssertFalse(app.descendants(matching: .any)["conf-image-decorative"].exists)
    }

    func testTapOnlyCardIsOneButtonThatTaps() throws {
        let card = app.buttons["conf-tap-card"]
        XCTAssertTrue(card.waitForExistence(timeout: 5))
        XCTAssertEqual(card.label, "Order #1042, Shipped today")
        card.tap()
        let tapped = NSPredicate(format: "label == 'Card tapped 1'")
        expectation(for: tapped, evaluatedWith: app.staticTexts["conf-status"])
        waitForExpectations(timeout: 5)
    }

    func testListItemsAreMergedButtons() throws {
        let item = app.buttons["Item 1"]
        XCTAssertTrue(item.waitForExistence(timeout: 5))
        item.tap()
        let selected = NSPredicate(format: "isSelected == true")
        expectation(for: selected, evaluatedWith: app.buttons["Item 1"])
        waitForExpectations(timeout: 5)
    }

    func testDialogOpensAsItsOwnScreen() throws {
        app.buttons["conf-alert"].tap()
        XCTAssertTrue(app.buttons["Delete"].waitForExistence(timeout: 5))
        XCTAssertFalse(app.buttons["conf-button"].exists, "only the dialog is in the tree while it is up")
        app.buttons["Cancel"].tap()
        XCTAssertTrue(app.buttons["conf-button"].waitForExistence(timeout: 5))
    }
}
