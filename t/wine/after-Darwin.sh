cat > /tmp/click.swift <<'S'
import CoreGraphics; import Foundation
let a = CommandLine.arguments
let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as! [[String: Any]]
for w in list { print(w["kCGWindowOwnerName"] ?? "", "|", w["kCGWindowName"] ?? "", "|", w["kCGWindowBounds"] ?? "") }
if a.count > 2, let w = list.first(where: { ($0["kCGWindowOwnerName"] as? String ?? "").contains(a[1]) }) {
  let b = w["kCGWindowBounds"] as! [String: Double]
  let p = CGPoint(x: b["X"]! + Double(a[2])!, y: b["Y"]! + b["Height"]! - Double(a[3])!)
  for t in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: p, mouseButton: .left)!.post(tap: .cghidEventTap); usleep(200000) }
  print("clicked", p)
}
S
swiftc -o /tmp/click /tmp/click.swift 2>&1 | grep error; /tmp/click YouTube 72 31; sleep 30; /tmp/click; shot picard1
