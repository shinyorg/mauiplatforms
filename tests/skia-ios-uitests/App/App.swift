import SwiftUI
import UIKit

/// The UI tests drive the installed gallery; this host only carries them. Its login form is the control for
/// AutofillTests: native UITextFields with the username and password content types, on the same simulator.
@main struct A11yHostApp: App { var body: some Scene { WindowGroup { LoginForm() } } }

struct LoginForm: UIViewRepresentable {
    func makeUIView(context: Context) -> UIStackView {
        let user = UITextField()
        user.placeholder = "Username"
        user.accessibilityIdentifier = "native-username"
        user.textContentType = .username
        user.borderStyle = .roundedRect
        let password = UITextField()
        password.placeholder = "Password"
        password.accessibilityIdentifier = "native-password"
        password.textContentType = .password
        password.isSecureTextEntry = true
        password.borderStyle = .roundedRect
        let stack = UIStackView(arrangedSubviews: [user, password])
        stack.axis = .vertical
        stack.spacing = 12
        return stack
    }

    func updateUIView(_ view: UIStackView, context: Context) {}
}
