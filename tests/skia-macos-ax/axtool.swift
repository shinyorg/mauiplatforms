import ApplicationServices
import Foundation

// axtool <pid> dump [maxDepth]
// axtool <pid> press <identifier|label>
// axtool <pid> setvalue <identifier|label> <text>
// axtool <pid> increment|decrement <identifier|label>
// axtool <pid> attr <identifier|label> <AXAttribute>
// axtool <pid> focus <identifier|label>
// axtool <pid> hittest x y          (screen, top-left origin)
// axtool <pid> focused
// axtool <pid> setrange <identifier|label> loc len

func attr(_ e: AXUIElement, _ name: String) -> AnyObject? {
    var v: AnyObject?
    let r = AXUIElementCopyAttributeValue(e, name as CFString, &v)
    return r == .success ? v : nil
}

func str(_ e: AXUIElement, _ name: String) -> String? {
    guard let v = attr(e, name) else { return nil }
    if CFGetTypeID(v) == AXValueGetTypeID() {
        let ax = v as! AXValue
        switch AXValueGetType(ax) {
        case .cgRect: var r = CGRect.zero; AXValueGetValue(ax, .cgRect, &r); return "\(Int(r.origin.x)),\(Int(r.origin.y)) \(Int(r.size.width))x\(Int(r.size.height))"
        case .cgPoint: var p = CGPoint.zero; AXValueGetValue(ax, .cgPoint, &p); return "\(Int(p.x)),\(Int(p.y))"
        case .cgSize: var s = CGSize.zero; AXValueGetValue(ax, .cgSize, &s); return "\(Int(s.width))x\(Int(s.height))"
        case .cfRange: var r = CFRange(); AXValueGetValue(ax, .cfRange, &r); return "{\(r.location),\(r.length)}"
        default: return "\(v)"
        }
    }
    return "\(v)"
}

func frame(_ e: AXUIElement) -> String {
    let p = str(e, kAXPositionAttribute) ?? "?"
    let s = str(e, kAXSizeAttribute) ?? "?"
    return "@\(p) \(s)"
}

func actions(_ e: AXUIElement) -> [String] {
    var names: CFArray?
    AXUIElementCopyActionNames(e, &names)
    return (names as? [String]) ?? []
}

func children(_ e: AXUIElement) -> [AXUIElement] {
    (attr(e, kAXChildrenAttribute) as? [AXUIElement]) ?? []
}

func describe(_ e: AXUIElement) -> String {
    var parts: [String] = [str(e, kAXRoleAttribute) ?? "?"]
    if let s = str(e, kAXSubroleAttribute) { parts.append("(\(s))") }
    if let t = str(e, kAXTitleAttribute), !t.isEmpty { parts.append("title=\"\(t)\"") }
    if let d = str(e, kAXDescriptionAttribute), !d.isEmpty { parts.append("desc=\"\(d)\"") }
    if let v = str(e, kAXValueAttribute), !v.isEmpty { parts.append("value=\"\(v)\"") }
    if let h = str(e, kAXHelpAttribute), !h.isEmpty { parts.append("help=\"\(h)\"") }
    if let i = str(e, "AXIdentifier"), !i.isEmpty { parts.append("id=\(i)") }
    if let p = str(e, kAXPlaceholderValueAttribute), !p.isEmpty { parts.append("placeholder=\"\(p)\"") }
    if let en = attr(e, kAXEnabledAttribute) as? Bool, !en { parts.append("disabled") }
    if let f = attr(e, kAXFocusedAttribute) as? Bool, f { parts.append("FOCUSED") }
    if let sel = attr(e, kAXSelectedAttribute) as? Bool, sel { parts.append("selected") }
    parts.append(frame(e))
    let a = actions(e).filter { $0 != "AXScrollToVisible" }
    if !a.isEmpty { parts.append("[\(a.joined(separator: ","))]") }
    return parts.joined(separator: " ")
}

func dump(_ e: AXUIElement, _ depth: Int, _ max: Int) {
    print(String(repeating: "  ", count: depth) + describe(e))
    if depth >= max { return }
    for c in children(e) { dump(c, depth + 1, max) }
}

func all(_ e: AXUIElement, _ depth: Int = 0) -> [AXUIElement] {
    if depth > 12 { return [e] }
    return [e] + children(e).flatMap { all($0, depth + 1) }
}

func find(_ app: AXUIElement, _ key: String) -> AXUIElement? {
    let elements = all(app)
    if key.hasPrefix("role:") { return elements.first { str($0, kAXRoleAttribute) == String(key.dropFirst(5)) } }
    return elements.first { str($0, "AXIdentifier") == key }
        ?? elements.first { str($0, kAXDescriptionAttribute) == key || str($0, kAXTitleAttribute) == key }
        ?? elements.first { str($0, kAXValueAttribute) == key }
}

let args = CommandLine.arguments
guard args.count >= 3, let pid = Int32(args[1]) else { print("usage"); exit(2) }
let app = AXUIElementCreateApplication(pid)
AXUIElementSetMessagingTimeout(app, 5)
let cmd = args[2]
func target() -> AXUIElement {
    guard let e = find(app, args[3]) else { print("NOTFOUND \(args[3])"); exit(1) }
    return e
}
switch cmd {
case "dump":
    let windows = (attr(app, kAXWindowsAttribute) as? [AXUIElement]) ?? []
    for w in windows { dump(w, 0, args.count > 3 ? Int(args[3])! : 8) }
case "press":
    let e = target(); print(describe(e)); print("AXPress -> \(AXUIElementPerformAction(e, kAXPressAction as CFString).rawValue)")
case "increment":
    let e = target(); print("AXIncrement -> \(AXUIElementPerformAction(e, kAXIncrementAction as CFString).rawValue)")
case "decrement":
    let e = target(); print("AXDecrement -> \(AXUIElementPerformAction(e, kAXDecrementAction as CFString).rawValue)")
case "showmenu":
    let e = target(); print("AXShowMenu -> \(AXUIElementPerformAction(e, kAXShowMenuAction as CFString).rawValue)")
case "setvalue":
    let e = target()
    var settable: DarwinBoolean = false
    AXUIElementIsAttributeSettable(e, kAXValueAttribute as CFString, &settable)
    print("settable=\(settable.boolValue) set -> \(AXUIElementSetAttributeValue(e, kAXValueAttribute as CFString, args[4] as CFString).rawValue)")
case "setrange":
    let e = target()
    var r = CFRange(location: Int(args[4])!, length: Int(args[5])!)
    let v = AXValueCreate(.cfRange, &r)!
    print("set range -> \(AXUIElementSetAttributeValue(e, kAXSelectedTextRangeAttribute as CFString, v).rawValue)")
case "focus":
    let e = target(); print("focus -> \(AXUIElementSetAttributeValue(e, kAXFocusedAttribute as CFString, kCFBooleanTrue).rawValue)")
case "attr":
    let e = target(); print("\(args[4]) = \(str(e, args[4]) ?? "nil")")
case "text":
    let e = target()
    for a in [kAXValueAttribute, kAXNumberOfCharactersAttribute, kAXSelectedTextRangeAttribute, kAXSelectedTextAttribute, kAXInsertionPointLineNumberAttribute, kAXVisibleCharacterRangeAttribute] {
        print("  \(a) = \(str(e, a) ?? "nil")")
    }
    var range = CFRange(location: 0, length: 3)
    let rv = AXValueCreate(.cfRange, &range)!
    var out: AnyObject?
    AXUIElementCopyParameterizedAttributeValue(e, kAXStringForRangeParameterizedAttribute as CFString, rv, &out)
    print("  AXStringForRange{0,3} = \(out.map { "\($0)" } ?? "nil")")
    AXUIElementCopyParameterizedAttributeValue(e, kAXBoundsForRangeParameterizedAttribute as CFString, rv, &out)
    if let o = out, CFGetTypeID(o) == AXValueGetTypeID() { var r = CGRect.zero; AXValueGetValue(o as! AXValue, .cgRect, &r); print("  AXBoundsForRange{0,3} = \(r)") }
case "scrolltovisible":
    let e = target(); print(describe(e)); print("AXScrollToVisible -> \(AXUIElementPerformAction(e, "AXScrollToVisible" as CFString).rawValue)")
case "observe":
    // observe <seconds> <then-command...>: logs notifications from the app while the rest of the arguments run as a child axtool command
    var observer: AXObserver?
    AXObserverCreate(pid, { _, element, name, _ in
        print("NOTIFY \(name) on \(describe(element))")
    }, &observer)
    for n in ["AXLayoutChanged", "AXValueChanged", "AXFocusedUIElementChanged", "AXSelectedTextChanged", "AXUIElementDestroyed", "AXTitleChanged", "AXCreated"] {
        AXObserverAddNotification(observer!, app, n as CFString, nil)
    }
    CFRunLoopAddSource(CFRunLoopGetCurrent(), AXObserverGetRunLoopSource(observer!), .defaultMode)
    let seconds = Double(args[3])!
    if args.count > 4 {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: CommandLine.arguments[0])
        p.arguments = [args[1]] + Array(args[4...])
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { try? p.run() }
    }
    CFRunLoopRunInMode(.defaultMode, seconds, false)
case "hittest":
    var hit: AXUIElement?
    AXUIElementCopyElementAtPosition(app, Float(args[3])!, Float(args[4])!, &hit)
    print(hit.map(describe) ?? "nil")
case "focused":
    let f = attr(app, kAXFocusedUIElementAttribute)
    print(f.map { describe($0 as! AXUIElement) } ?? "nil")
default:
    print("unknown")
}
