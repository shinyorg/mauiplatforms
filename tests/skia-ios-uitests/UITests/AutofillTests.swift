import XCTest

/// Password AutoFill on the Skia iOS host: a login form's fields tell UIKit their textContentType (the field before a
/// password field is its username), so the keyboard's QuickType bar offers the Passwords key there, and not on an
/// ordinary field. On the gallery's "Accessibility conformance" page: "Search the docs", then the greeting entry
/// (username) and the password entry.
final class AutofillTests: XCTestCase {
    var app: XCUIApplication!

    override func setUpWithError() throws {
        continueAfterFailure = false
        // AUTOFILL_APP (TEST_RUNNER_AUTOFILL_APP to xcodebuild) runs these against the Impeller or Maui.Graphics
        // gallery instead: org.shiny.impeller.sample, org.shiny.mauigraphics.sample.
        let bundle = ProcessInfo.processInfo.environment["AUTOFILL_APP"] ?? "org.shiny.skia.sample"
        app = XCUIApplication(bundleIdentifier: bundle)
        for hook in ["SKIA_PAGE", "IMPELLER_PAGE", "MG_PAGE"] {
            app.launchEnvironment[hook] = "Accessibility conformance"
        }
        app.launch()
        XCTAssertTrue(element("conf-password").waitForExistence(timeout: 20))
    }

    func element(_ id: String) -> XCUIElement { app.descendants(matching: .any)[id] }

    /// The QuickType bar's AutoFill key ("Passwords", with a key icon), however this iOS labels it.
    var passwordsKey: XCUIElement {
        app.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS[c] 'Passwords' OR label CONTAINS[c] 'AutoFill'")).firstMatch
    }

    func focus(_ id: String) {
        element(id).tap()
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5), "the keyboard came up for \(id)")
        sleep(2)
        let shot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        shot.name = id
        shot.lifetime = .keepAlways
        add(shot)
    }

    func testPasswordFieldOffersPasswords() throws {
        focus("conf-password")
        XCTAssertTrue(passwordsKey.waitForExistence(timeout: 5), "the QuickType bar offers Passwords on the password field\n\(app.debugDescription)")
    }

    func testUsernameFieldOffersPasswords() throws {
        focus("conf-entry")
        XCTAssertTrue(passwordsKey.waitForExistence(timeout: 5), "the QuickType bar offers Passwords on the username field\n\(app.debugDescription)")
    }

    /// The hidden UITextField hands the keyboard's keys to the drawn field: a letter goes in, delete takes it out.
    func testTypingInLoginFieldReachesTheField() throws {
        focus("conf-entry")
        let field = element("conf-entry")
        let before = field.value as? String ?? ""
        app.keyboards.keys["z"].tap()
        let typed = field.value as? String ?? ""
        XCTAssertEqual(typed.count, before.count + 1, "a letter went in: \(typed)")
        XCTAssertTrue(typed.contains("z"), "the letter is z: \(typed)")
        app.keyboards.keys["delete"].tap()
        XCTAssertEqual(field.value as? String ?? "", before, "delete took it out")
    }

    func testOrdinaryFieldDoesNotOfferPasswords() throws {
        focus("conf-entry-placeholder")
        XCTAssertFalse(passwordsKey.waitForExistence(timeout: 3), "an ordinary field has no Passwords key")
    }
}

/// The control: native UITextFields with the same content types in the test host, on the same simulator. When these
/// get no Passwords key either, the simulator has no Password AutoFill, and AutofillTests can't show anything there.
final class NativeAutofillControlTests: XCTestCase {
    func testNativePasswordFieldOffersPasswords() throws {
        let app = XCUIApplication()
        app.launch()
        let field = app.secureTextFields["native-password"]
        XCTAssertTrue(field.waitForExistence(timeout: 10))
        field.tap()
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        sleep(2)
        let shot = XCTAttachment(screenshot: app.screenshot())
        shot.name = "native-password"
        shot.lifetime = .keepAlways
        add(shot)
        let key = app.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS[c] 'Passwords' OR label CONTAINS[c] 'AutoFill'")).firstMatch
        XCTAssertTrue(key.waitForExistence(timeout: 5), "native field offers Passwords\n\(app.debugDescription)")
    }
}
