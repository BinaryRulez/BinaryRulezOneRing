#!/bin/bash
set -uo pipefail
APP="$HOME/Applications/BinaryRulezOneRing.app"; mkdir -p "$HOME/Applications"; ditto dist/BinaryRulezOneRing.app "$APP"
defaults write com.binaryrulez.onering language fr
cat > /tmp/w.swift <<'S'
import CoreGraphics
import Foundation
let pid = Int(CommandLine.arguments[1])!
for w in CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? [] where w["kCGWindowOwnerPID"] as? Int == pid && w["kCGWindowLayer"] as? Int == 0 {
  let b = w["kCGWindowBounds"] as! [String: Double]; print("BOUNDS", w["kCGWindowNumber"]!, b)
  if CommandLine.arguments.count > 2 {
    let dx = Double(CommandLine.arguments[2])!, dy = Double(CommandLine.arguments[3])!
    let x = dx == 0 ? b["X"]! + 300 : b["X"]! + 600 - 1, y = b["Y"]! + b["Height"]! - 1
    func e(_ t: CGEventType, _ x: Double, _ y: Double) { CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: CGPoint(x: x, y: y), mouseButton: .left)!.post(tap: .cghidEventTap); usleep(60000) }
    e(.mouseMoved, x, y); e(.leftMouseDown, x, y)
    for i in 1...10 { e(.leftMouseDragged, x + dx * Double(i) / 10, y + dy * Double(i) / 10) }
    e(.leftMouseUp, x + dx, y + dy)
  }
  break
}
S
swiftc /tmp/w.swift -o /tmp/w
P() { pgrep -f "Applications/BinaryRulezOneRing.app" | head -1; }
pic() { screencapture -x -o -l "$(/tmp/w $(P) | awk '{print $2}')" /tmp/a.png; echo "PIC $1 $(base64 -i /tmp/a.png | tr -d '\n')"; }
open "$APP" --args --show; sleep 10; /tmp/w $(P)
/tmp/w $(P) 0 120; sleep 1; echo taller; /tmp/w $(P); pic win
/tmp/w $(P) 50 -500; sleep 1; echo smallest; /tmp/w $(P); pic screen
/tmp/w $(P) 0 90; sleep 2; echo chosen; /tmp/w $(P); defaults read com.binaryrulez.onering windowHeight
pkill -f "$APP"; sleep 2; open "$APP" --args --show; sleep 5; echo again; /tmp/w $(P)
pkill -f "$APP"; /bin/bash install.sh --uninstall; true
