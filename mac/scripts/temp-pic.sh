#!/bin/bash
# TEMP
set -uo pipefail
defaults write com.binaryrulez.onering language fr
mkdir -p "$HOME/Applications"; ditto dist/BinaryRulezOneRing.app "$HOME/Applications/BinaryRulezOneRing.app"
open "$HOME/Applications/BinaryRulezOneRing.app" --args --show; sleep 12
P=$(pgrep -f "Applications/BinaryRulezOneRing.app" | head -1)
cat > /tmp/w.swift <<'S'
import CoreGraphics
import Foundation
let pid = Int(CommandLine.arguments[1])!, click = CommandLine.arguments.count > 2
for w in CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? [] where w["kCGWindowOwnerPID"] as? Int == pid {
  let layer = w["kCGWindowLayer"] as! Int, b = w["kCGWindowBounds"] as! [String: Any]
  if click, layer == 25 { let p = CGPoint(x: (b["X"] as! Double) + 10, y: (b["Y"] as! Double) + 10)
    for t in [CGEventType.rightMouseDown, .rightMouseUp] { CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: p, mouseButton: .right)!.post(tap: .cghidEventTap); usleep(100000) } }
  if !click { print(layer, w["kCGWindowNumber"]!, b) }
}
S
echo "PID $P"; [ -n "$P" ] || exit 0
swift /tmp/w.swift $P
pic() { echo "PIC $1 $(base64 -i "$2" | tr -d '\n')"; }
W=$(swift /tmp/w.swift $P | awk '$1==0{print $2; exit}')
screencapture -x -o -l "$W" /tmp/a.png && pic win /tmp/a.png
swift /tmp/w.swift $P click; sleep 2
screencapture -x /tmp/b.png && sips -Z 1600 -s format jpeg -s formatOptions 60 /tmp/b.png --out /tmp/b.jpg >/dev/null && pic screen /tmp/b.jpg
pkill -f Applications/BinaryRulezOneRing.app; /bin/bash install.sh --uninstall; true
