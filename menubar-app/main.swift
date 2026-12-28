import Cocoa
import Foundation
import WebKit

let showUsageNotification = Notification.Name("com.m4tinbeigi.antigravity.showUsage")

if CommandLine.arguments.contains("--trigger-usage") {
    DistributedNotificationCenter.default().postNotificationName(
        showUsageNotification,
        object: nil,
        userInfo: nil,
        deliverImmediately: true
    )
    exit(0)
}

class UsageWindowController: NSObject, WKScriptMessageHandler, NSWindowDelegate {
    var window: NSWindow?
    var webView: WKWebView?
    let onRefreshRequested: () -> Void

    init(onRefreshRequested: @escaping () -> Void) {
        self.onRefreshRequested = onRefreshRequested
        super.init()
    }

    func show(htmlPath: String) {
        DispatchQueue.main.async {
            if self.window == nil {
                let rect = NSRect(x: 0, y: 0, width: 480, height: 700)
                let win = NSWindow(
                    contentRect: rect,
                    styleMask: [.titled, .closable, .miniaturizable, .resizable],
                    backing: .buffered,
                    defer: false
                )
                win.title = "Antigravity 额度监控"
                win.titlebarAppearsTransparent = true
                win.backgroundColor = NSColor(red: 11/255.0, green: 15/255.0, blue: 25/255.0, alpha: 1.0)
                win.appearance = NSAppearance(named: .darkAqua)
                win.isReleasedWhenClosed = false
                win.delegate = self
                win.center()

                let config = WKWebViewConfiguration()
                config.userContentController.add(self, name: "refresh")
                let wv = WKWebView(frame: win.contentView!.bounds, configuration: config)
                wv.autoresizingMask = [.width, .height]
                wv.setValue(false, forKey: "drawsBackground")
                win.contentView?.addSubview(wv)

                self.window = win
                self.webView = wv
            }

            let fileURL = URL(fileURLWithPath: htmlPath)
            let dirURL = fileURL.deletingLastPathComponent()
            self.webView?.loadFileURL(fileURL, allowingReadAccessTo: dirURL)
            self.window?.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
        }
    }

    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        if message.name == "refresh" {
            onRefreshRequested()
        }
    }
}

private struct QuotaAccount: Decodable, Equatable {
    let key: String
    let email: String
    let isActive: Bool
    let isSnapshot: Bool
    let gemini5h: QuotaDisplay?
    let geminiWeekly: QuotaDisplay?
    let claude5h: QuotaDisplay?
    let claudeWeekly: QuotaDisplay?

    var hasQuota: Bool { [gemini5h, geminiWeekly, claude5h, claudeWeekly].contains { $0 != nil } }

    init(key: String, email: String, isActive: Bool, isSnapshot: Bool,
         gemini5h: QuotaDisplay? = nil, geminiWeekly: QuotaDisplay? = nil,
         claude5h: QuotaDisplay? = nil, claudeWeekly: QuotaDisplay? = nil) {
        self.key = key
        self.email = email
        self.isActive = isActive
        self.isSnapshot = isSnapshot
        self.gemini5h = gemini5h
        self.geminiWeekly = geminiWeekly
        self.claude5h = claude5h
        self.claudeWeekly = claudeWeekly
    }

    private struct Field: CodingKey {
        let stringValue: String
        var intValue: Int? { nil }
        init(_ value: String) { stringValue = value }
        init?(stringValue: String) { self.init(stringValue) }
        init?(intValue: Int) { return nil }
    }

    init(from decoder: Decoder) throws {
        let fields = try decoder.container(keyedBy: Field.self)
        let now = Date()
        func quota(_ prefix: String) throws -> QuotaDisplay? {
            try CachedQuota(
                remainingPct: fields.decodeIfPresent(Double.self, forKey: Field("\(prefix)_pct")),
                resetsIn: fields.decodeIfPresent(String.self, forKey: Field("\(prefix)_resets_in")),
                resetTime: fields.decodeIfPresent(String.self, forKey: Field("\(prefix)_reset_time")),
                resetISO: fields.decodeIfPresent(String.self, forKey: Field("\(prefix)_reset_iso"))
            ).display(at: now)
        }
        try self.init(
            key: fields.decode(String.self, forKey: Field("key")),
            email: fields.decode(String.self, forKey: Field("email")),
            isActive: fields.decode(Bool.self, forKey: Field("is_active")),
            isSnapshot: fields.decode(Bool.self, forKey: Field("is_snapshot")),
            gemini5h: quota("gemini_5h"), geminiWeekly: quota("gemini_weekly"),
            claude5h: quota("claude_5h"), claudeWeekly: quota("claude_weekly")
        )
    }
}

private struct UsageSnapshot: Decodable {
    let activeKey: String?
    let accounts: [QuotaAccount]
    var autoStatus: String? = nil

    enum CodingKeys: String, CodingKey {
        case activeKey = "active_key"
        case accounts
        case autoStatus = "auto_status"
    }
}

private struct QuotaDisplay: Equatable {
    let pct: Double
    let countdown: String
    let resetTime: String?
}

private struct CachedQuota: Decodable {
    let name: String?
    let remainingPct: Double?
    let resetsIn: String?
    let resetTime: String?
    let resetISO: String?

    private static let fiveHourMaxSeconds: TimeInterval = 19800
    private static let iso8601 = ISO8601DateFormatter()
    private static let fractionalISO8601: ISO8601DateFormatter = {
        let formatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return formatter
    }()

    enum CodingKeys: String, CodingKey {
        case name
        case remainingPct = "remaining_pct"
        case resetsIn = "resets_in"
        case resetTime = "reset_time"
        case resetISO = "reset_iso"
    }

    init(name: String? = nil, remainingPct: Double?, resetsIn: String?, resetTime: String?, resetISO: String?) {
        self.name = name
        self.remainingPct = remainingPct
        self.resetsIn = resetsIn
        self.resetTime = resetTime
        self.resetISO = resetISO
    }

    func isWeeklyHorizon(at now: Date) -> Bool {
        guard let resetISO = resetISO,
              let target = Self.fractionalISO8601.date(from: resetISO) ?? Self.iso8601.date(from: resetISO),
              Calendar(identifier: .iso8601).component(.year, from: target) > 1971
        else { return false }
        return target.timeIntervalSince(now) > Self.fiveHourMaxSeconds
    }

    func display(at now: Date) -> QuotaDisplay? {
        guard let remainingPct = remainingPct, remainingPct.isFinite else { return nil }
        guard let resetISO = resetISO,
              let target = Self.fractionalISO8601.date(from: resetISO) ?? Self.iso8601.date(from: resetISO)
        else { return QuotaDisplay(pct: remainingPct, countdown: resetsIn ?? "--", resetTime: resetTime) }
        guard Calendar(identifier: .iso8601).component(.year, from: target) > 1971 else {
            return QuotaDisplay(pct: remainingPct, countdown: "--", resetTime: nil)
        }

        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = .current
        formatter.dateFormat = "yyyy-MM-dd HH:mm:ss zzz"
        let localTime = formatter.string(from: target)
        let remaining = target.timeIntervalSince(now)
        if remaining <= 0 { return QuotaDisplay(pct: 100, countdown: "已重置", resetTime: localTime) }
        let seconds = Int(ceil(remaining))
        let days = seconds / 86400
        let hours = seconds % 86400 / 3600
        let minutes = seconds % 3600 / 60
        var parts: [String] = []
        if days > 0 { parts.append("\(days)天") }
        if hours > 0 { parts.append("\(hours)小时") }
        if days == 0 && minutes > 0 { parts.append("\(minutes)分") }
        if parts.isEmpty { parts.append("1分") }
        return QuotaDisplay(pct: remainingPct, countdown: parts.joined(), resetTime: localTime)
    }
}

private struct CachedAccount: Decodable {
    let email: String?
    let daily: CachedQuota?
    let weekly: CachedQuota?
    let gemini5h: CachedQuota?
    let geminiWeekly: CachedQuota?
    let claude5h: CachedQuota?
    let claudeWeekly: CachedQuota?

    enum CodingKeys: String, CodingKey {
        case email
        case daily
        case weekly
        case gemini5h = "gemini_5h"
        case geminiWeekly = "gemini_weekly"
        case claude5h = "claude_5h"
        case claudeWeekly = "claude_weekly"
    }

    func row(key: String, email fallbackEmail: String, activeKey: String?, now: Date) -> QuotaAccount {
        let address = email.flatMap { $0.isEmpty || $0 == "Unknown" ? nil : $0 } ?? fallbackEmail
        let rawG5 = gemini5h ?? daily
        let g5Poisoned = rawG5?.isWeeklyHorizon(at: now) == true
        let rawC5 = claude5h
        let c5Poisoned = rawC5?.isWeeklyHorizon(at: now) == true
        let gemini5hDisplay = g5Poisoned ? nil : rawG5?.display(at: now)
        let geminiWeeklyDisplay = (geminiWeekly ?? (g5Poisoned ? rawG5 : nil))?.display(at: now)
        let claude5hDisplay = c5Poisoned ? nil : rawC5?.display(at: now)
        let fallbackClaudeWeekly = (weekly?.name != "Gemini Weekly" && weekly?.name != "Weekly Limit (Claude & GPT)") ? weekly : nil
        let claudeWeeklyDisplay = (claudeWeekly ?? (c5Poisoned ? rawC5 : nil) ?? fallbackClaudeWeekly)?.display(at: now)
        return QuotaAccount(
            key: key, email: address, isActive: key == activeKey,
            isSnapshot: key != activeKey && [gemini5hDisplay, geminiWeeklyDisplay, claude5hDisplay, claudeWeeklyDisplay].contains { $0 != nil },
            gemini5h: gemini5hDisplay, geminiWeekly: geminiWeeklyDisplay, claude5h: claude5hDisplay, claudeWeekly: claudeWeeklyDisplay
        )
    }
}

private struct UsageCache: Decodable {
    let activeKey: String?
    let accounts: [String: CachedAccount]
    let quotaSummaryVersion: Int?
    let fetchedAt: [String: TimeInterval]?
    let activeTokenHash: String?
    let unsavedTokenHash: String?

    enum CodingKeys: String, CodingKey {
        case activeKey = "active_key"
        case accounts
        case quotaSummaryVersion = "quota_summary_version"
        case fetchedAt = "fetched_at"
        case activeTokenHash = "active_token_hash"
        case unsavedTokenHash = "unsaved_token_hash"
    }
}

class QuotaRingView: NSView {
    static let green = NSColor(red: 0.36, green: 0.60, blue: 0.26, alpha: 1)

    private let pct: Double?

    init(frame: NSRect, pct: Double?) {
        self.pct = pct
        super.init(frame: frame)
    }

    required init?(coder: NSCoder) { return nil }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let lineWidth: CGFloat = 2.2
        let circle = bounds.insetBy(dx: lineWidth / 2, dy: lineWidth / 2)
        let track = NSBezierPath(ovalIn: circle)
        track.lineWidth = lineWidth
        NSColor.white.withAlphaComponent(0.15).setStroke()
        track.stroke()

        guard let pct = pct, pct.isFinite, pct > 0 else { return }
        let color: NSColor
        if pct > 50 {
            color = Self.green
        } else if pct >= 20 {
            color = NSColor(red: 0.96, green: 0.62, blue: 0.04, alpha: 1)
        } else {
            color = NSColor(red: 0.94, green: 0.27, blue: 0.27, alpha: 1)
        }
        color.setStroke()
        if pct >= 100 {
            track.stroke()
        } else {
            let arc = NSBezierPath()
            arc.appendArc(
                withCenter: NSPoint(x: circle.midX, y: circle.midY),
                radius: circle.width / 2,
                startAngle: 90, endAngle: 90 - CGFloat(pct / 100 * 360), clockwise: true
            )
            arc.lineWidth = lineWidth
            arc.lineCapStyle = .round
            arc.stroke()
        }
    }
}

private class QuotaAccountRow: NSButton {
    let account: QuotaAccount
    private var hoverArea: NSTrackingArea?
    private var hovered = false

    override var isFlipped: Bool { false }

    init(frame: NSRect, account: QuotaAccount) {
        self.account = account
        super.init(frame: frame)
        isBordered = false
        title = ""
        setButtonType(.momentaryPushIn)
        setAccessibilityLabel(account.email)
        let windows = [("Gemini 5h", account.gemini5h), ("Gemini 周", account.geminiWeekly),
                       ("Claude 5h", account.claude5h), ("Claude 周", account.claudeWeekly)]
        toolTip = ([account.email] + windows.map { label, quota in
            "\(label) 重置：\(Self.availableTime(quota?.resetTime) ?? "--")"
        }).joined(separator: "\n")
        setAccessibilityHelp(toolTip)

        let quotaStart: CGFloat = 82
        let quotaWidth = (bounds.width - quotaStart - 10) / 2
        let headerY = bounds.height - 26
        let dot = NSTextField(labelWithString: account.isActive ? "●" : "○")
        dot.frame = NSRect(x: 12, y: headerY, width: 17, height: 17)
        dot.font = .systemFont(ofSize: 11)
        dot.textColor = account.isActive ? QuotaRingView.green : .tertiaryLabelColor
        addSubview(dot)

        let status = account.isActive ? "当前使用" : account.isSnapshot ? "快照" : ""
        let name = NSTextField(labelWithString: account.email)
        name.frame = NSRect(x: 30, y: headerY, width: bounds.width - (status.isEmpty ? 42 : 108), height: 18)
        name.font = .systemFont(ofSize: 13, weight: account.isActive ? .semibold : .regular)
        name.lineBreakMode = .byTruncatingMiddle
        addSubview(name)

        if !status.isEmpty {
            let badge = NSTextField(labelWithString: status)
            badge.frame = NSRect(x: bounds.width - 70, y: headerY, width: 58, height: 16)
            badge.font = .systemFont(ofSize: 10, weight: .medium)
            badge.textColor = account.isActive ? QuotaRingView.green : .secondaryLabelColor
            badge.alignment = .right
            addSubview(badge)
        }

        for (label, y, short, weekly) in [("Gemini", 36.0, account.gemini5h, account.geminiWeekly),
                                           ("Claude", 10.0, account.claude5h, account.claudeWeekly)] {
            let group = NSTextField(labelWithString: label)
            group.frame = NSRect(x: 12, y: y, width: quotaStart - 20, height: 17)
            group.font = .systemFont(ofSize: 11, weight: .semibold)
            group.textColor = .secondaryLabelColor
            addSubview(group)
            addQuota(at: quotaStart, y: y, width: quotaWidth, label: "5h", quota: short)
            addQuota(at: quotaStart + quotaWidth, y: y, width: quotaWidth, label: "周", quota: weekly)
        }
    }

    required init?(coder: NSCoder) { return nil }

    private static func availableTime(_ value: String?) -> String? {
        guard let value = value, !value.isEmpty, value != "N/A", value != "--" else { return nil }
        return value
    }

    private func addQuota(at x: CGFloat, y: CGFloat, width: CGFloat, label: String, quota: QuotaDisplay?) {
        let caption = NSTextField(labelWithString: label)
        caption.frame = NSRect(x: x, y: y, width: 22, height: 16)
        caption.font = .systemFont(ofSize: 11, weight: .medium)
        caption.textColor = .secondaryLabelColor
        addSubview(caption)

        let pct = quota?.pct
        let percentage = pct.map {
            let value = min(100, max(0, $0))
            return String(format: "%.0f%% 剩余", value)
        } ?? "--"
        let text = NSTextField(labelWithString: percentage)
        text.frame = NSRect(x: x + 25, y: y - 1, width: 74, height: 18)
        text.font = .monospacedDigitSystemFont(ofSize: 12, weight: .medium)
        addSubview(text)
        addSubview(QuotaRingView(frame: NSRect(x: x + 101, y: y, width: 16, height: 16), pct: pct))

        let resetLabel = Self.availableTime(quota?.countdown) ?? (pct == 100 ? "已满" : "--")
        let reset = NSTextField(labelWithString: resetLabel)
        reset.frame = NSRect(x: x + 127, y: y, width: width - 131, height: 16)
        reset.font = .systemFont(ofSize: 11)
        reset.textColor = .secondaryLabelColor
        addSubview(reset)
    }

    override func hitTest(_ point: NSPoint) -> NSView? {
        return super.hitTest(point) == nil ? nil : self
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let hoverArea = hoverArea {
            removeTrackingArea(hoverArea)
        }
        let area = NSTrackingArea(
            rect: bounds, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect],
            owner: self, userInfo: nil
        )
        addTrackingArea(area)
        hoverArea = area
    }

    override func mouseEntered(with event: NSEvent) {
        hovered = true
        needsDisplay = true
    }

    override func mouseExited(with event: NSEvent) {
        hovered = false
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.white.withAlphaComponent(hovered && !account.isActive ? 0.12 : 0.06).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 8, yRadius: 8).fill()
        super.draw(dirtyRect)
    }
}

private class QuotaListView: NSView {
    override var isFlipped: Bool { true }
}

class MenuBarManager: NSObject, NSPopoverDelegate {
    private var statusItem: NSStatusItem!
    private let agyBin: String
    private var usageWindow: UsageWindowController!
    private let accountsDirectory = FileManager.default.homeDirectoryForCurrentUser
        .appendingPathComponent(".gemini/accounts", isDirectory: true)
    private let popover = NSPopover()
    private let content = NSViewController()
    private let width: CGFloat = 540
    private let rowHeight: CGFloat = 94
    private var rowsView: NSScrollView?
    private var refreshButton: NSButton!
    private var lowRiskButton: NSButton!
    private var autoRefreshButton: NSButton!
    private var autoSwitchButton: NSButton!
    private var resumeButton: NSButton!
    private let resumeInfo = NSTextField(labelWithString: "")
    private let resultButton = NSButton(title: "续跑结果", target: nil, action: nil)
    private var resumeDirectory: URL { accountsDirectory.appendingPathComponent("task_resume") }

    private let familyMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let thresholdMenu = NSPopUpButton(frame: .zero, pullsDown: false)
    private let autoStatus = NSTextField(labelWithString: "")
    private var checkingSwitch = false
    private var lowRiskMode = true
    private var autoRefreshEnabled = true
    private var autoRefreshTimer: Timer?
    private var readyTaskTimer: Timer?
    private var lastReadyCheck: TimeInterval = 0
    private let autoRefreshInterval: TimeInterval = 60.0
    private var visibleAccounts: [QuotaAccount]?
    private var refreshing = false
    private var isSwitching = false
    private var pendingRefresh: (force: Bool, queryAll: Bool, activeOnly: Bool)?
    private var outsideClickMonitor: Any?
    private var localEventMonitor: Any?

    override init() {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let candidates = [
            "/opt/homebrew/bin/agy-switch",
            "/usr/local/bin/agy-switch",
            home.appendingPathComponent(".local/bin/agy-switch").path,
            home.appendingPathComponent("antigravity-account-switcher/switcher_core.py").path
        ]
        agyBin = candidates.first(where: FileManager.default.isExecutableFile(atPath:)) ?? "agy-switch"
        super.init()
        usageWindow = UsageWindowController { [weak self] in
            self?.fetchAndShowUsage(force: true)
        }
    }

    private func makeMenuBarIcon(remainingPct: Double?) -> NSImage {
        let size = NSSize(width: 18, height: 18)
        let image = NSImage(size: size, flipped: false) { _ in
            let center = NSPoint(x: 9.0, y: 9.0)
            let radius: CGFloat = 7.4
            let ringWidth: CGFloat = 1.5

            // Subtle outer quota ring track
            let track = NSBezierPath()
            track.appendArc(withCenter: center, radius: radius, startAngle: 0, endAngle: 360)
            track.lineWidth = ringWidth
            NSColor.black.withAlphaComponent(0.26).setStroke()
            track.stroke()

            // Active remaining-quota arc (clockwise from 12 o'clock)
            let pct = remainingPct.map { min(100.0, max(0.0, $0)) } ?? 100.0
            if pct > 0.5 {
                let arc = NSBezierPath()
                let sweep = CGFloat(pct / 100.0) * 360.0
                if pct >= 99.5 {
                    arc.appendArc(withCenter: center, radius: radius, startAngle: 0, endAngle: 360)
                } else {
                    arc.appendArc(withCenter: center, radius: radius, startAngle: 90, endAngle: 90 - sweep, clockwise: true)
                    arc.lineCapStyle = .round
                }
                arc.lineWidth = ringWidth
                NSColor.black.withAlphaComponent(0.95).setStroke()
                arc.stroke()
            }

            // Sculpted Antigravity arch ("A") centered inside the ring
            let arch = NSBezierPath()
            arch.move(to: NSPoint(x: 5.4, y: 5.85))
            arch.curve(
                to: NSPoint(x: 8.15, y: 12.8),
                controlPoint1: NSPoint(x: 6.2, y: 8.3),
                controlPoint2: NSPoint(x: 7.05, y: 11.1)
            )
            arch.curve(
                to: NSPoint(x: 9.85, y: 12.8),
                controlPoint1: NSPoint(x: 8.55, y: 13.5),
                controlPoint2: NSPoint(x: 9.45, y: 13.5)
            )
            arch.curve(
                to: NSPoint(x: 12.6, y: 5.85),
                controlPoint1: NSPoint(x: 10.95, y: 11.1),
                controlPoint2: NSPoint(x: 11.8, y: 8.3)
            )
            arch.curve(
                to: NSPoint(x: 10.95, y: 5.85),
                controlPoint1: NSPoint(x: 12.45, y: 5.15),
                controlPoint2: NSPoint(x: 11.2, y: 5.15)
            )
            arch.curve(
                to: NSPoint(x: 9.0, y: 9.85),
                controlPoint1: NSPoint(x: 10.3, y: 8.0),
                controlPoint2: NSPoint(x: 9.7, y: 9.85)
            )
            arch.curve(
                to: NSPoint(x: 7.05, y: 5.85),
                controlPoint1: NSPoint(x: 8.3, y: 9.85),
                controlPoint2: NSPoint(x: 7.7, y: 8.0)
            )
            arch.curve(
                to: NSPoint(x: 5.4, y: 5.85),
                controlPoint1: NSPoint(x: 6.8, y: 5.15),
                controlPoint2: NSPoint(x: 5.55, y: 5.15)
            )
            arch.close()
            NSColor.black.setFill()
            arch.fill()
            return true
        }
        image.isTemplate = true
        image.accessibilityDescription = "Antigravity 账号切换器"
        return image
    }

    private func activeRemainingPct(from snapshot: UsageSnapshot) -> Double? {
        guard let active = snapshot.accounts.first(where: \.isActive) else { return nil }
        return active.gemini5h?.pct
    }

    private func statusToolTip(from snapshot: UsageSnapshot) -> String {
        guard let activeKey = snapshot.activeKey else {
            return "Antigravity 账号切换器"
        }
        guard let active = snapshot.accounts.first(where: \.isActive) else {
            return "Antigravity 账号切换器 [\(activeKey)]"
        }
        var parts: [String] = []
        if let g5 = active.gemini5h?.pct {
            parts.append("Gemini \(Int(round(g5)))%")
        }
        if let c5 = active.claude5h?.pct {
            parts.append("Claude \(Int(round(c5)))%")
        }
        if parts.isEmpty {
            return "Antigravity 账号切换器 [\(activeKey)]"
        }
        return "Antigravity 账号切换器 [\(activeKey)] • \(parts.joined(separator: " / "))"
    }

    func setup() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let button = statusItem.button {
            button.image = makeMenuBarIcon(remainingPct: nil)
            button.imagePosition = .imageOnly
            button.title = ""
            button.toolTip = "Antigravity 账号切换器"
            button.target = self
            button.action = #selector(onStatusClick(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }

        content.view = NSView()
        popover.contentViewController = content
        popover.behavior = .transient
        popover.delegate = self
        popover.appearance = NSAppearance(named: .darkAqua)

        let title = NSTextField(labelWithString: "Antigravity 账号额度")
        title.font = .systemFont(ofSize: 15, weight: .semibold)
        title.frame = NSRect(x: 22, y: 0, width: 220, height: 20)
        title.autoresizingMask = [.minYMargin]
        content.view.addSubview(title)

        autoRefreshButton = NSButton(checkboxWithTitle: "自动刷新", target: self, action: #selector(onAutoRefreshChanged))
        autoRefreshButton.toolTip = "每 1 分钟自动刷新当前登录账号的额度并更新菜单栏圆环（不查询其他未登录账号）"
        autoRefreshButton.frame = NSRect(x: width - 274, y: 0, width: 86, height: 26)
        autoRefreshButton.autoresizingMask = [.minYMargin]
        content.view.addSubview(autoRefreshButton)
        updateAutoRefreshSetting()

        lowRiskButton = NSButton(checkboxWithTitle: "低风险", target: self, action: #selector(onLowRiskChanged))
        lowRiskButton.toolTip = "低风险模式：常规刷新仅查询当前账号。手动全量刷新和自动切号触发时会查询备用账号"
        lowRiskButton.frame = NSRect(x: width - 182, y: 0, width: 76, height: 26)
        lowRiskButton.autoresizingMask = [.minYMargin]
        content.view.addSubview(lowRiskButton)
        updateLowRiskSetting()

        refreshButton = NSButton(title: "🔄 刷新", target: self, action: #selector(onRefresh))
        refreshButton.bezelStyle = .rounded
        refreshButton.toolTip = "立即强制实时查询所有已保存账号（低风险模式下点此也会执行一次全量刷新）"
        refreshButton.frame = NSRect(x: width - 100, y: 0, width: 86, height: 26)
        refreshButton.autoresizingMask = [.minYMargin]
        content.view.addSubview(refreshButton)

        let actions: [(String, Selector)] = [
            ("➕ 添加账号", #selector(onAddWizard)),
            ("💾 保存当前", #selector(onSaveAccount)),
            ("📊 详情", #selector(onViewUsage)),
            ("🚀 打开", #selector(onOpenAntigravity)),
            ("退出", #selector(onQuit))
        ]
        let footer = NSView(frame: NSRect(x: 12, y: 10, width: width - 24, height: 26))
        let spacing: CGFloat = 4
        let buttonWidth = (footer.bounds.width - CGFloat(actions.count - 1) * spacing) / CGFloat(actions.count)
        for (index, item) in actions.enumerated() {
            let (title, action) = item
            let button = NSButton(title: title, target: self, action: action)
            button.bezelStyle = .rounded
            button.font = .systemFont(ofSize: 11.5)
            button.frame = NSRect(x: CGFloat(index) * (buttonWidth + spacing), y: 0, width: buttonWidth, height: 26)
            footer.addSubview(button)
        }
        content.view.addSubview(footer)

        let separator = NSBox(frame: NSRect(x: 14, y: 44, width: width - 28, height: 1))
        separator.boxType = .separator
        content.view.addSubview(separator)

        setupAutoSwitch()
        content.view.frame.size = NSSize(width: width, height: 193)
        title.frame.origin.y = 160
        autoRefreshButton.frame.origin.y = 158
        lowRiskButton.frame.origin.y = 158
        refreshButton.frame.origin.y = 158

        DistributedNotificationCenter.default().addObserver(
            self,
            selector: #selector(onExternalShowUsage),
            name: showUsageNotification,
            object: nil
        )
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(onAppResignActive),
            name: NSApplication.didResignActiveNotification,
            object: nil
        )
        NSWorkspace.shared.notificationCenter.addObserver(
            self,
            selector: #selector(onSystemWillSleep),
            name: NSWorkspace.willSleepNotification,
            object: nil
        )
        NSWorkspace.shared.notificationCenter.addObserver(
            self,
            selector: #selector(onSystemDidWake),
            name: NSWorkspace.didWakeNotification,
            object: nil
        )

        // Initialize menu bar icon ring with cached active 5h quota immediately on startup
        let (initialSnapshot, initialNeedsRefresh) = loadLocalUsage()
        if let button = statusItem.button {
            button.image = makeMenuBarIcon(remainingPct: activeRemainingPct(from: initialSnapshot))
            button.toolTip = statusToolTip(from: initialSnapshot)
        }
        scheduleAutoRefreshTimer()
        if autoRefreshEnabled && initialNeedsRefresh {
            DispatchQueue.main.asyncAfter(deadline: .now() + 2.0) { [weak self] in
                guard let self = self, self.autoRefreshEnabled, !self.isSwitching, !self.refreshing else { return }
                self.refreshQuotas(force: false, queryAll: false, activeOnly: true)
            }
        }
    }

    private func stopAutoRefreshTimer() {
        autoRefreshTimer?.invalidate()
        autoRefreshTimer = nil
        readyTaskTimer?.invalidate()
        readyTaskTimer = nil
    }

    private func scheduleAutoRefreshTimer() {
        stopAutoRefreshTimer()
        guard autoRefreshEnabled else { return }
        let timer = Timer(timeInterval: autoRefreshInterval, repeats: true) { [weak self] _ in
            self?.onAutoRefreshTick()
        }
        timer.tolerance = 3.0
        RunLoop.main.add(timer, forMode: .common)
        autoRefreshTimer = timer
        // This inexpensive local check never queries a provider unless a new
        // fully stopped task needs a quota decision.
        let ready = Timer(timeInterval: 4, repeats: true) { [weak self] _ in
            self?.checkStoppedTask()
        }
        ready.tolerance = 0.5
        RunLoop.main.add(ready, forMode: .common)
        readyTaskTimer = ready
    }

    private func checkStoppedTask() {
        guard autoRefreshEnabled, autoSwitchButton?.state == .on, resumeButton?.state == .on,
              !isSwitching, !refreshing,
              let data = try? Data(contentsOf: resumeDirectory.appendingPathComponent("state.json")),
              let state = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              state["worker"] == nil,
              let tasks = state["tasks"] as? [String: [String: Any]], tasks.count == 1,
              let task = tasks.values.first, task["phase"] as? String == "ready",
              task["kind"] as? String == "app",
              let ts = task["ts"] as? TimeInterval, ts > lastReadyCheck else { return }
        let age = Date().timeIntervalSince1970 - ts
        guard age >= 12, age < 60 else { return }
        lastReadyCheck = ts
        onAutoRefreshTick()
    }

    private func onAutoRefreshTick() {
        guard autoRefreshEnabled, !isSwitching, !refreshing else { return }
        let check = autoSwitchButton.state == .on
        refreshQuotas(force: true, queryAll: false, activeOnly: true, checkSwitch: check)
    }

    @objc private func onSystemWillSleep() {
        stopAutoRefreshTimer()
    }

    @objc private func onSystemDidWake() {
        guard autoRefreshEnabled else { return }
        scheduleAutoRefreshTimer()
        DispatchQueue.main.asyncAfter(deadline: .now() + 5.0) { [weak self] in
            guard let self = self, self.autoRefreshEnabled, !self.isSwitching, !self.refreshing else { return }
            self.refreshQuotas(force: true, queryAll: false, activeOnly: true)
        }
    }

    private func closePopover() {
        stopDismissMonitors()
        if popover.isShown {
            popover.performClose(nil)
        }
    }

    private func startDismissMonitors() {
        stopDismissMonitors()
        outsideClickMonitor = NSEvent.addGlobalMonitorForEvents(
            matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]
        ) { [weak self] _ in
            guard let self = self, self.popover.isShown else { return }
            self.closePopover()
        }
        localEventMonitor = NSEvent.addLocalMonitorForEvents(
            matching: [.leftMouseDown, .rightMouseDown, .keyDown]
        ) { [weak self] event in
            guard let self = self, self.popover.isShown else { return event }
            if event.type == .keyDown, event.keyCode == 53 {
                self.closePopover()
                return nil
            }
            if event.type == .leftMouseDown || event.type == .rightMouseDown {
                let popWin = self.popover.contentViewController?.view.window
                let statusWin = self.statusItem.button?.window
                if event.window !== popWin && event.window !== statusWin {
                    self.closePopover()
                }
            }
            return event
        }
    }

    private func stopDismissMonitors() {
        if let monitor = outsideClickMonitor {
            NSEvent.removeMonitor(monitor)
            outsideClickMonitor = nil
        }
        if let monitor = localEventMonitor {
            NSEvent.removeMonitor(monitor)
            localEventMonitor = nil
        }
    }

    func popoverDidClose(_ notification: Notification) {
        stopDismissMonitors()
    }

    @objc private func onAppResignActive() {
        if popover.isShown {
            closePopover()
        }
    }

    @objc private func onStatusClick(_ button: NSStatusBarButton) {
        if NSApp.currentEvent?.type == .rightMouseUp {
            onQuit()
        } else if popover.isShown {
            closePopover()
        } else {
            updateAutoRefreshSetting()
            syncAutoSwitch()
            updateLowRiskSetting()
            let (snapshot, needsRefresh) = loadLocalUsage()
            render(snapshot)
            NSApp.activate(ignoringOtherApps: true)
            popover.show(relativeTo: button.bounds, of: button, preferredEdge: .minY)
            popover.contentViewController?.view.window?.makeKey()
            startDismissMonitors()
            if needsRefresh {
                refreshQuotas(force: false)
            }
        }
    }

    private var settingsURL: URL { accountsDirectory.appendingPathComponent("settings.json") }

    private func readSettings() -> [String: Any] {
        (try? Data(contentsOf: settingsURL))
            .flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] } ?? [:]
    }

    private func setupAutoSwitch() {
        autoSwitchButton = NSButton(checkboxWithTitle: "自动切号", target: self, action: #selector(changeAutoSwitch))
        autoSwitchButton.frame = NSRect(x: 20, y: 50, width: 86, height: 26)
        autoSwitchButton.toolTip = "每分钟检查所选模型组。5 小时或周额度达到阈值时，检查备用账号并在空闲时重启 Antigravity。"
        content.view.addSubview(autoSwitchButton)
        familyMenu.addItems(withTitles: ["Gemini", "Claude / GPT"])
        familyMenu.frame = NSRect(x: 109, y: 49, width: 126, height: 28)
        familyMenu.toolTip = "未检测到任务时监控此模型组。开启续跑后优先跟随任务使用的模型。"
        for value in 1...50 { thresholdMenu.addItem(withTitle: "≤ \(value)%") }
        thresholdMenu.frame = NSRect(x: 239, y: 49, width: 86, height: 28)
        thresholdMenu.toolTip = "5 小时或每周剩余额度触发值"
        for menu in [familyMenu, thresholdMenu] {
            menu.target = self
            menu.action = #selector(changeAutoSwitch)
            menu.font = .systemFont(ofSize: 12)
            content.view.addSubview(menu)
        }
        autoStatus.frame = NSRect(x: 330, y: 54, width: 188, height: 18)
        autoStatus.alignment = .right
        autoStatus.font = .systemFont(ofSize: 11.5)
        autoStatus.textColor = .secondaryLabelColor
        autoStatus.lineBreakMode = .byTruncatingTail
        content.view.addSubview(autoStatus)
        resumeButton = NSButton(checkboxWithTitle: "自动续跑", target: self, action: #selector(changeAutoSwitch))
        resumeButton.frame = NSRect(x: 20, y: 82, width: 86, height: 26)
        resumeButton.toolTip = "自动切号开启时，跟随桌面任务模型。切号后在原工作目录通过 AGY CLI 继续。关闭不会中断已提交的任务。"
        content.view.addSubview(resumeButton)
        resumeInfo.frame = NSRect(x: 114, y: 86, width: 203, height: 18)
        resumeInfo.font = .systemFont(ofSize: 12)
        resumeInfo.textColor = .secondaryLabelColor
        resumeInfo.lineBreakMode = .byTruncatingTail
        content.view.addSubview(resumeInfo)
        let stops = NSButton(title: "暂停记录", target: self, action: #selector(showStops))
        stops.bezelStyle = .rounded
        stops.frame = NSRect(x: 319, y: 81, width: 96, height: 28)
        content.view.addSubview(stops)
        resultButton.bezelStyle = .rounded
        resultButton.frame = NSRect(x: 414, y: 81, width: 110, height: 28)
        resultButton.target = self
        resultButton.action = #selector(openResumeResult)
        content.view.addSubview(resultButton)
        syncAutoSwitch()
    }

    private class StopPicker: NSPopUpButton {
        var choices: [Bool] = []
        weak var resume: NSButton?
        @objc func changed() {
            let index = indexOfSelectedItem
            resume?.isEnabled = choices.indices.contains(index) && choices[index]
        }
    }

    private struct StoppedTask: Decodable {
        let id: String
        let ts: TimeInterval
        let project: String
        let family: String
        let reason: String
        let status: String
        let canRun: Bool

        var description: String {
            let states = ["recent": "刚停下 · 待自动续跑", "pending": "历史 · 待确认",
                          "updated": "历史 · 已有新进展", "submitted": "已提交", "returned": "已返回",
                          "review": "历史 · 需核对结果", "canceled": "已取消", "unknown": "早期记录 · 待核对"]
            let date = DateFormatter()
            date.dateFormat = "MM-dd HH:mm:ss"
            return "\(date.string(from: Date(timeIntervalSince1970: ts)))   \(states[status] ?? status)   \(project) · \(id.prefix(8))   \(reason)"
        }
    }

    @objc private func showStops() {
        closePopover()
        DispatchQueue.global(qos: .userInitiated).async {
            let rows = self.runProcess(["--resume-history"], captureOutput: true).flatMap {
                try? JSONDecoder().decode([StoppedTask].self, from: $0)
            }
            DispatchQueue.main.async {
                let alert = NSAlert()
                alert.messageText = "任务暂停记录"
                guard let rows = rows, !rows.isEmpty else {
                    alert.informativeText = rows == nil ? "暂时无法读取记录。" : "过去 30 天没有可识别的暂停记录。"
                    alert.runModal()
                    return
                }
                let picker = StopPicker(frame: NSRect(x: 0, y: 0, width: 650, height: 28), pullsDown: false)
                picker.autoenablesItems = false
                for item in rows { picker.menu?.addItem(withTitle: item.description, action: nil, keyEquivalent: "") }
                picker.selectItem(at: 0)
                alert.accessoryView = picker
                alert.informativeText = "10 分钟内刚停下的任务可自动续跑。历史任务只在你确认后交给当前账号，且须没有其他任务。早期记录仅供核对。"
                alert.addButton(withTitle: "关闭")
                let resume = alert.addButton(withTitle: "用当前账号续跑")
                picker.resume = resume
                picker.choices = rows.map { $0.canRun }
                picker.target = picker
                picker.action = #selector(StopPicker.changed)
                picker.changed()
                guard alert.runModal() == .alertSecondButtonReturn, rows.indices.contains(picker.indexOfSelectedItem) else { return }
                let row = rows[picker.indexOfSelectedItem]
                guard row.canRun else { return }
                let confirm = NSAlert()
                confirm.messageText = "确认续跑这条历史对话？"
                confirm.informativeText = row.description + "\n将把进度交给当前账号的 AGY CLI。请先确认没有手动完成过该任务。"
                confirm.addButton(withTitle: "取消")
                confirm.addButton(withTitle: "确认续跑")
                guard confirm.runModal() == .alertSecondButtonReturn else { return }
                DispatchQueue.global(qos: .userInitiated).async {
                    let data = self.runProcess(["--resume-stopped", row.id, String(row.ts)], captureOutput: true)
                    let message = data.flatMap { String(data: $0, encoding: .utf8) } ?? "续跑检查失败，请核对任务。"
                    DispatchQueue.main.async {
                        self.updateResumeInfo()
                        let result = NSAlert()
                        result.messageText = message
                        result.runModal()
                    }
                }
            }
        }
    }

    @objc private func openResumeResult() {
        let url = resumeDirectory.appendingPathComponent("latest.txt")
        if FileManager.default.fileExists(atPath: url.path) {
            NSWorkspace.shared.open(url)
        }
    }

    private func updateResumeInfo() {
        let stateURL = resumeDirectory.appendingPathComponent("state.json")
        let state = (try? Data(contentsOf: stateURL))
            .flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] } ?? [:]
        resultButton.isEnabled = FileManager.default.fileExists(atPath: resumeDirectory.appendingPathComponent("latest.txt").path)
        if state["worker"] != nil {
            resumeInfo.stringValue = "AGY CLI 正在后台续跑"
        } else if resumeButton.state != .on || !resumeButton.isEnabled {
            resumeInfo.stringValue = "已暂停"
        } else if let tasks = state["tasks"] as? [String: [String: Any]], tasks.count == 1,
                  let task = tasks.values.first, task["phase"] as? String == "ready",
                  let ts = task["ts"] as? TimeInterval {
            let age = Date().timeIntervalSince1970 - ts
            resumeInfo.stringValue = age >= 0 && age < 600 ? "刚停下 · 等待自动续跑" : "历史暂停 · 需手动确认"
        } else if let tasks = state["tasks"] as? [String: Any], !tasks.isEmpty {
            resumeInfo.stringValue = "已检测到 \(tasks.count) 个桌面或待续任务"
        } else {
            resumeInfo.stringValue = state["last"] as? String ?? "等待桌面任务 · 自动跟随模型组"
        }
    }

    private func syncAutoSwitch() {
        let settings = readSettings()
        let enabled = settings["auto_switch"] as? Bool ?? false
        let family = settings["auto_family"] as? String == "claude" ? 1 : 0
        let threshold = settings["auto_threshold"] as? Int ?? 5
        autoSwitchButton.state = enabled ? .on : .off
        resumeButton.state = settings["auto_resume"] as? Bool == true ? .on : .off
        resumeButton.isEnabled = enabled && autoRefreshEnabled
        updateResumeInfo()
        familyMenu.selectItem(at: family)
        thresholdMenu.selectItem(at: (1...50).contains(threshold) ? threshold - 1 : 4)
        if !enabled { autoStatus.stringValue = "已关闭" }
        else if !autoRefreshEnabled { autoStatus.stringValue = "自动刷新已暂停" }
        else if autoStatus.stringValue.isEmpty { autoStatus.stringValue = "等待首次检查" }
    }

    @objc private func changeAutoSwitch() {
        var settings = readSettings()
        let enabled = autoSwitchButton.state == .on
        if enabled && (settings["auto_switch"] as? Bool) != true {
            let alert = NSAlert()
            alert.messageText = "开启自动切号？"
            alert.informativeText = "平时每分钟只检查当前账号。额度过低时，即使在低风险模式下也会查询备用账号。会话文件 2 分钟无写入后会尝试重启 Antigravity，仍可能中断长任务。第三方使用登录凭证可能导致 Antigravity 访问受限。"
            alert.addButton(withTitle: "开启")
            alert.addButton(withTitle: "取消")
            guard alert.runModal() == .alertFirstButtonReturn else {
                syncAutoSwitch()
                return
            }
            settings["auto_refresh"] = true
        }
        settings["auto_switch"] = enabled
        settings["auto_resume"] = resumeButton.state == .on
        settings["auto_family"] = familyMenu.indexOfSelectedItem == 1 ? "claude" : "gemini"
        settings["auto_threshold"] = thresholdMenu.indexOfSelectedItem + 1
        do {
            try FileManager.default.createDirectory(at: accountsDirectory, withIntermediateDirectories: true)
            try JSONSerialization.data(withJSONObject: settings).write(to: settingsURL, options: .atomic)
        } catch {
            NSSound.beep()
        }
        autoStatus.stringValue = ""
        updateAutoRefreshSetting()
        syncAutoSwitch()
    }

    private func updateLowRiskSetting() {
        lowRiskMode = readSettings()["low_risk_mode"] as? Bool ?? true
        lowRiskButton.state = lowRiskMode ? .on : .off
    }

    private func updateAutoRefreshSetting() {
        let enabled = readSettings()["auto_refresh"] as? Bool ?? true
        autoRefreshEnabled = enabled
        autoRefreshButton.state = enabled ? .on : .off
        if enabled {
            if autoRefreshTimer == nil {
                scheduleAutoRefreshTimer()
            }
        } else {
            stopAutoRefreshTimer()
        }
    }

    @objc private func onAutoRefreshChanged() {
        let enabled = autoRefreshButton.state == .on
        var settings = readSettings()
        settings["auto_refresh"] = enabled
        do {
            try FileManager.default.createDirectory(at: accountsDirectory, withIntermediateDirectories: true)
            let data = try JSONSerialization.data(withJSONObject: settings)
            try data.write(to: settingsURL, options: .atomic)
        } catch {
            updateAutoRefreshSetting()
            NSSound.beep()
            return
        }

        autoRefreshEnabled = enabled
        autoStatus.stringValue = ""
        syncAutoSwitch()
        if enabled {
            scheduleAutoRefreshTimer()
            if !isSwitching && !refreshing {
                refreshQuotas(force: true, queryAll: false, activeOnly: true)
            }
        } else {
            stopAutoRefreshTimer()
        }
    }

    @objc private func onLowRiskChanged() {
        let enabled = lowRiskButton.state == .on
        var settings = readSettings()
        settings["low_risk_mode"] = enabled
        do {
            try FileManager.default.createDirectory(at: accountsDirectory, withIntermediateDirectories: true)
            let data = try JSONSerialization.data(withJSONObject: settings)
            try data.write(to: settingsURL, options: .atomic)
        } catch {
            updateLowRiskSetting()
            NSSound.beep()
            return
        }

        lowRiskMode = enabled
        let (snapshot, needsRefresh) = loadLocalUsage()
        render(snapshot)
        if !enabled || needsRefresh || refreshing {
            refreshQuotas(force: !enabled)
        }
    }

    private func loadLocalUsage() -> (UsageSnapshot, Bool) {
        let manifestURL = accountsDirectory.appendingPathComponent("manifest.json")
        let cacheURL = accountsDirectory.appendingPathComponent("usage_cache.json")
        let manifest = (try? Data(contentsOf: manifestURL))
            .flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: [String: Any]] } ?? [:]
        let cacheDate = (try? cacheURL.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate
        let cacheData = try? Data(contentsOf: cacheURL)
        let decoder = JSONDecoder()
        let cache = cacheData.flatMap { try? decoder.decode(UsageCache.self, from: $0) }
        let cachedAccounts = cache?.accounts
            ?? cacheData.flatMap { try? decoder.decode([String: CachedAccount].self, from: $0) }
            ?? [:]
        let activeKey = cache?.activeKey ?? (cache == nil && cachedAccounts["当前账号"] != nil ? "当前账号" : nil)
        let hasQuotaSummary = cache?.quotaSummaryVersion == 2
        let now = Date()

        var keys = Set(manifest.keys)
        if activeKey == "当前账号" {
            keys.insert("当前账号")
        }
        let sortedKeys = keys.sorted { lhs, rhs in
            if lhs == activeKey { return rhs != activeKey }
            if rhs == activeKey { return false }
            return lhs < rhs
        }
        let accounts = sortedKeys.map { key in
            let matchesToken = key != "当前账号" || (cache?.activeTokenHash ?? cache?.unsavedTokenHash) == cache?.unsavedTokenHash
            let email = (manifest[key]?["email"] as? String).flatMap { $0.isEmpty ? nil : $0 } ?? key
            if matchesToken, let entry = cachedAccounts[key] {
                return entry.row(key: key, email: email, activeKey: activeKey, now: now)
            }
            return QuotaAccount(key: key, email: email, isActive: key == activeKey, isSnapshot: false)
        }
        let manifestDate = (try? manifestURL.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate
        let liveAccounts = lowRiskMode ? accounts.filter(\.isActive) : accounts
        let staleQuota = liveAccounts.contains { account in
            if !account.hasQuota { return true }
            let fetched = cache?.fetchedAt?[account.key].map(Date.init(timeIntervalSince1970:))
                ?? (cache?.fetchedAt == nil ? cacheDate : nil)
            return fetched.map { now.timeIntervalSince($0) >= 45 } ?? true
        }
        let needsRefresh = !hasQuotaSummary || activeKey == nil || staleQuota
            || (cacheDate.map { (manifestDate ?? .distantPast) > $0 } ?? true)
        return (UsageSnapshot(activeKey: activeKey, accounts: accounts), needsRefresh)
    }

    private func render(_ snapshot: UsageSnapshot) {
        if let button = statusItem.button {
            button.image = makeMenuBarIcon(remainingPct: activeRemainingPct(from: snapshot))
            button.toolTip = statusToolTip(from: snapshot)
        }

        let listHeight = CGFloat(max(1, snapshot.accounts.count)) * rowHeight
        let screenHeight = statusItem.button?.window?.screen?.visibleFrame.height ?? 600
        let availableRows = max(1, floor((screenHeight - 193) / rowHeight))
        let height = min(listHeight, availableRows * rowHeight)
        if visibleAccounts == snapshot.accounts, rowsView?.frame.height == height { return }
        visibleAccounts = snapshot.accounts

        let list = QuotaListView(frame: NSRect(x: 0, y: 0, width: width - 32, height: listHeight))
        let scrollView = NSScrollView(frame: NSRect(x: 16, y: 116, width: list.bounds.width, height: height))
        scrollView.drawsBackground = false
        scrollView.hasVerticalScroller = listHeight > height
        scrollView.scrollerStyle = .overlay
        scrollView.documentView = list

        for (index, account) in snapshot.accounts.enumerated() {
            let frame = NSRect(x: 0, y: CGFloat(index) * rowHeight, width: list.bounds.width, height: rowHeight - 5)
            let row = QuotaAccountRow(frame: frame, account: account)
            if !account.isActive {
                row.target = self
                row.action = #selector(onSwitchAccount(_:))
            }
            list.addSubview(row)
        }
        if snapshot.accounts.isEmpty {
            let message = NSTextField(labelWithString: "暂无已保存账号，请点击下方“保存当前”或“添加账号”")
            message.textColor = .secondaryLabelColor
            message.alignment = .center
            message.frame = NSRect(x: 0, y: (rowHeight - 18) / 2, width: list.bounds.width, height: 18)
            list.addSubview(message)
        }

        let hadRows = rowsView != nil
        rowsView?.removeFromSuperview()
        rowsView = scrollView
        content.view.addSubview(scrollView)
        let size = NSSize(width: width, height: height + 159)
        content.view.setFrameSize(size)
        popover.contentSize = size
        if popover.isShown && !hadRows {
            scrollView.alphaValue = 0
            NSAnimationContext.runAnimationGroup { context in
                context.duration = 0.16
                scrollView.animator().alphaValue = 1
            }
        }
    }

    private func runProcess(_ args: [String], captureOutput: Bool = false) -> Data? {
        let task = Process()
        if agyBin.hasPrefix("/") {
            task.executableURL = URL(fileURLWithPath: agyBin)
            task.arguments = args
        } else {
            task.executableURL = URL(fileURLWithPath: "/usr/bin/env")
            task.arguments = [agyBin] + args
        }

        let output = captureOutput ? Pipe() : nil
        if let output = output {
            task.standardOutput = output
        }
        do {
            try task.run()
        } catch {
            return nil
        }
        let data = output?.fileHandleForReading.readDataToEndOfFile() ?? Data()
        task.waitUntilExit()
        return task.terminationStatus == 0 ? data : nil
    }

    private func refreshQuotas(force: Bool, queryAll: Bool = false, activeOnly: Bool = false, checkSwitch: Bool = false) {
        guard !refreshing else {
            let prev = pendingRefresh
            let nextForce = force || (prev?.force ?? false)
            let nextAll = queryAll || (prev?.queryAll ?? false)
            let nextActiveOnly = !nextAll && activeOnly && (prev?.activeOnly ?? true)
            pendingRefresh = (nextForce, nextAll, nextActiveOnly)
            return
        }
        refreshing = true
        checkingSwitch = checkSwitch
        if checkSwitch { autoStatus.stringValue = "正在检查…" }
        refreshButton.title = "刷新中..."
        refreshButton.isEnabled = false

        let qos: DispatchQoS.QoSClass = (activeOnly && !popover.isShown) ? .utility : .userInitiated
        DispatchQueue.global(qos: qos).async {
            var args = ["--usage-json"]
            if checkSwitch { args.append("--auto-check") }
            if force { args.append("--force") }
            if queryAll {
                args.append("--all")
            } else if activeOnly {
                args.append("--active-only")
            }
            let result = self.runProcess(args, captureOutput: true).flatMap {
                try? JSONDecoder().decode(UsageSnapshot.self, from: $0)
            }
            DispatchQueue.main.async {
                self.refreshing = false
                self.checkingSwitch = false
                self.updateResumeInfo()
                if checkSwitch && self.autoSwitchButton.state == .on && self.autoRefreshEnabled {
                    self.autoStatus.stringValue = result?.autoStatus ?? "检查失败，下次重试"
                }
                if let pending = self.pendingRefresh {
                    self.pendingRefresh = nil
                    self.refreshQuotas(force: pending.force, queryAll: pending.queryAll, activeOnly: pending.activeOnly)
                    return
                }
                self.refreshButton.title = "🔄 刷新"
                self.refreshButton.isEnabled = true
                if let result = result {
                    self.render(result)
                }
            }
        }
    }

    private func runAccountAction(_ args: [String]) {
        guard !checkingSwitch, !isSwitching else { NSSound.beep(); return }
        isSwitching = true
        DispatchQueue.global(qos: .userInitiated).async {
            let ok = self.runProcess(args) != nil
            DispatchQueue.main.async {
                self.isSwitching = false
                if ok { self.refreshQuotas(force: false) }
            }
        }
    }

    private var dashboardPath: String {
        return accountsDirectory.appendingPathComponent("usage_dashboard.html").path
    }

    @objc func onExternalShowUsage() {
        if FileManager.default.fileExists(atPath: dashboardPath) {
            usageWindow.show(htmlPath: dashboardPath)
        } else {
            fetchAndShowUsage(force: false)
        }
    }

    func fetchAndShowUsage(force: Bool) {
        DispatchQueue.global(qos: .userInitiated).async {
            let args = force ? ["--usage-html", "--force"] : ["--usage-html"]
            if self.runProcess(args) != nil, FileManager.default.fileExists(atPath: self.dashboardPath) {
                self.usageWindow.show(htmlPath: self.dashboardPath)
            }
        }
    }

    @objc private func onRefresh() {
        updateAutoRefreshSetting()
        updateLowRiskSetting()
        let (snapshot, _) = loadLocalUsage()
        render(snapshot)
        refreshQuotas(force: true, queryAll: true)
    }

    @objc private func onSwitchAccount(_ sender: QuotaAccountRow) {
        guard !isSwitching, !checkingSwitch else { NSSound.beep(); return }
        isSwitching = true
        popover.performClose(nil)
        statusItem.button?.toolTip = "Antigravity 账号切换器 [正在切换到 \(sender.account.key)...]"
        let key = sender.account.key
        DispatchQueue.global(qos: .userInitiated).async {
            let ok = self.runProcess(["--switch=" + key]) != nil
            DispatchQueue.main.async {
                self.isSwitching = false
                if ok {
                    let (snapshot, _) = self.loadLocalUsage()
                    self.render(snapshot)
                    DispatchQueue.main.asyncAfter(deadline: .now() + 6.0) {
                        self.refreshQuotas(force: true, queryAll: false, activeOnly: true)
                    }
                }
            }
        }
    }

    @objc private func onAddWizard() {
        popover.performClose(nil)
        runAccountAction(["--wizard"])
    }

    @objc private func onViewUsage() {
        popover.performClose(nil)
        fetchAndShowUsage(force: false)
    }

    @objc private func onSaveAccount() {
        runAccountAction(["--save"])
    }

    @objc private func onOpenAntigravity() {
        popover.performClose(nil)
        NSWorkspace.shared.open(URL(fileURLWithPath: "/Applications/Antigravity.app"))
    }

    @objc private func onQuit() {
        stopAutoRefreshTimer()
        NSApp.terminate(nil)
    }
}

class AppDelegate: NSObject, NSApplicationDelegate {
    let manager = MenuBarManager()

    func applicationDidFinishLaunching(_ notification: Notification) {
        manager.setup()
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
