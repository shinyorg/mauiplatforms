import XCTest

/// Drives SampleTv with the Siri Remote, headlessly, from a script passed in the environment
/// (xcodebuild hands TEST_RUNNER_X to the runner as X):
///   TV_BUNDLE   the app (default com.shinysoft.mauitvos)
///   TV_PAGE     SAMPLETV_PAGE for the launch (empty: don't launch, act on whatever is in front)
///   TV_FOCUS    SAMPLETV_FOCUS for the launch
///   TV_OUT      a host folder the screenshots are written to
///   TV_SCRIPT   steps separated by ';':
///     up down left right select menu playpause home   press a button
///     hold-<button>:<seconds>                          press and hold
///     repeat:<n>:<button>                              press n times
///     wait:<seconds>                                   pause
///     shot:<name>                                      screenshot to TV_OUT/<name>.png
///     openurl:<url>                                    open a URL (deep links) through the system
///     launch / terminate                               the app again (same environment)
final class RemoteDriverTests: XCTestCase {
    func testScript() throws {
        let env = ProcessInfo.processInfo.environment
        let bundle = env["TV_BUNDLE"].flatMap { $0.isEmpty ? nil : $0 } ?? "com.shinysoft.mauitvos"
        let out = env["TV_OUT"] ?? NSTemporaryDirectory()
        let script = env["TV_SCRIPT"] ?? ""
        try FileManager.default.createDirectory(atPath: out, withIntermediateDirectories: true)

        let app = XCUIApplication(bundleIdentifier: bundle)
        app.launchEnvironment["SAMPLETV_PAGE"] = env["TV_PAGE"] ?? ""
        app.launchEnvironment["SAMPLETV_FOCUS"] = env["TV_FOCUS"] ?? ""
        if !(env["TV_PAGE"] ?? "").isEmpty {
            app.launch()
            sleep(4)
        }

        let remote = XCUIRemote.shared
        for raw in script.split(separator: ";") {
            let step = raw.trimmingCharacters(in: .whitespaces)
            let parts = step.split(separator: ":").map(String.init)
            switch parts.first ?? "" {
            case "wait":
                Thread.sleep(forTimeInterval: Double(parts.count > 1 ? parts[1] : "1") ?? 1)
            case "shot":
                let name = parts.count > 1 ? parts[1] : "shot"
                let png = XCUIScreen.main.screenshot().pngRepresentation
                try png.write(to: URL(fileURLWithPath: out).appendingPathComponent("\(name).png"))
                print("[driver] shot \(name)")
            case "repeat":
                let count = Int(parts.count > 1 ? parts[1] : "1") ?? 1
                if parts.count > 2, let button = Self.button(parts[2]) {
                    for _ in 0..<count {
                        remote.press(button)
                        Thread.sleep(forTimeInterval: 0.35)
                    }
                }
            case "openurl":
                let url = step.dropFirst("openurl:".count)
                XCUIDevice.shared.system.open(URL(string: String(url))!)
                print("[driver] openurl \(url)")
            case "launch":
                app.launch()
                sleep(4)
            case "terminate":
                app.terminate()
            default:
                if step.hasPrefix("hold-"), let button = Self.button(String(parts[0].dropFirst(5))) {
                    remote.press(button, forDuration: Double(parts.count > 1 ? parts[1] : "1") ?? 1)
                } else if let button = Self.button(parts.first ?? "") {
                    remote.press(button)
                    Thread.sleep(forTimeInterval: 0.35)
                } else if !step.isEmpty {
                    XCTFail("unknown step: \(step)")
                }
            }
            print("[driver] \(step)")
        }
    }

    static func button(_ name: String) -> XCUIRemote.Button? {
        switch name {
        case "up": return .up
        case "down": return .down
        case "left": return .left
        case "right": return .right
        case "select": return .select
        case "menu": return .menu
        case "playpause": return .playPause
        case "home": return .home
        default: return nil
        }
    }
}
