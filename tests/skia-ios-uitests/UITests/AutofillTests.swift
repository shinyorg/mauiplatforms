import XCTest

/// Password AutoFill on the Skia iOS host: a login form's fields tell UIKit their textContentType (the field before a
/// password field is its username), so the keyboard's QuickType bar offers the Passwords key there, and not on an
/// ordinary field. On the gallery's "Accessibility conformance" page: "Search the docs", then the greeting entry
/// (username) and the password entry.
final class AutofillTests: XCTestCase {
    var app: XCUIApplication!

    override func setUpWithError() throws {
        continueAfterFailure = false
        app = XCUIApplication(bundleIdentifier: "org.shiny.skia.sample")
        app.launchEnvironment["SKIA_PAGE"] = "Accessibility conformance"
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
        let shot = XCTAttachment(screenshot: app.screenshot())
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
