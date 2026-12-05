import SwiftUI
import ReplayKit

/// Control this iPhone from the laptop: the laptop is a Bluetooth keyboard and mouse for the phone, and the phone
/// shares its screen so you can see what you're doing in the laptop's iPhone window.
struct PhoneControlView: View {
    @Environment(AppModel.self) private var model
    @State private var sharing = UIScreen.main.isCaptured
    @State private var status: String?
    @State private var launcher = BroadcastLauncher()
    private let poll = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                CardBox {
                    HStack(spacing: 12) {
                        Image(systemName: sharing ? "record.circle.fill" : "rectangle.on.rectangle")
                            .font(.system(size: 22, weight: .semibold))
                            .foregroundStyle(sharing ? Theme.red : Theme.purple)
                        VStack(alignment: .leading, spacing: 3) {
                            Text(sharing ? "Sharing your screen" : "Share your screen with the laptop")
                                .font(.system(size: 17, weight: .bold, design: .rounded))
                            Text(sharing ? "Your laptop shows this iPhone in its iPhone window. Tap the red status pill or come back here to stop."
                                         : "The laptop shows this iPhone in a window, so you can see what you tap. Works anywhere over Tailscale.")
                                .font(.system(size: 13, design: .rounded)).foregroundStyle(Theme.dim)
                        }
                    }
                    ZStack {
                        // iOS's own picker button: it fills this area (taps land on it directly), and our visible
                        // button below also presses it, so a tap works either way
                        BroadcastPicker(launcher: launcher).frame(height: 50).opacity(0.02)
                        Button { launcher.start() } label: {
                            Text(sharing ? "Stop sharing" : "Share screen with laptop")
                                .font(.system(size: 16, weight: .semibold, design: .rounded))
                                .foregroundStyle(sharing ? .white : Theme.onAccent)
                                .frame(maxWidth: .infinity).frame(height: 50)
                                .background(sharing ? Theme.cardHi : Theme.accent, in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                        }
                        .buttonStyle(PressStyle())
                    }
                    if BroadcastPicker.extensionID == nil {
                        Label("The screen-sharing part of Cat Bridge is missing from this install. Install the .ipa again with Sideloadly: open Advanced options and untick \"Remove App Extensions (PlugIns)\". A free Apple ID also needs 3 free App IDs for Cat Bridge; Sideloadly shows how many are left.", systemImage: "exclamationmark.triangle.fill")
                            .font(.system(size: 13, weight: .medium, design: .rounded)).foregroundStyle(Theme.yellow)
                    }
                    if let status {
                        Label(status, systemImage: status.hasPrefix("Stopped") ? "exclamationmark.triangle.fill" : status.hasPrefix("Sharing") ? "checkmark.circle.fill" : "arrow.triangle.2.circlepath")
                            .font(.system(size: 13, weight: .medium, design: .rounded))
                            .foregroundStyle(status.hasPrefix("Stopped") ? Theme.yellow : status.hasPrefix("Sharing") ? Theme.green : Theme.dim)
                    }
                    Text("Start it from here so the screen sharing can get your pairing. iOS asks you to confirm, then counts down 3 seconds. You can also start it from Control Center: hold Screen Recording and choose Cat Bridge.")
                        .font(.system(size: 12, design: .rounded)).foregroundStyle(Theme.faint)
                }

                Text("SET UP ONCE").font(.system(size: 12, weight: .semibold, design: .rounded)).foregroundStyle(Theme.dim).padding(.leading, 4).padding(.top, 6)
                step(1, "Turn it on on the laptop", "Cat Center → iPhone → Control my iPhone → Use this PC as my iPhone's mouse and keyboard.", icon: "laptopcomputer")
                step(2, "Pair the laptop's Bluetooth", "Settings → Bluetooth → under Other Devices, tap your laptop's name and accept. It shows up like a keyboard.", icon: "dot.radiowaves.left.and.right",
                     link: ("Open Settings", URL(string: UIApplication.openSettingsURLString)!))
                step(3, "Turn on AssistiveTouch", "Settings → Accessibility → Touch → AssistiveTouch → On. This gives the phone a pointer the laptop can move. You can hide the floating button: set Idle Opacity to 15%.", icon: "hand.point.up.left")
                step(4, "Share your screen", "Use the button above whenever you want to see the phone on the laptop.", icon: "rectangle.on.rectangle")

                CardBox {
                    Label("Good to know", systemImage: "info.circle").font(.system(size: 15, weight: .semibold, design: .rounded))
                    VStack(alignment: .leading, spacing: 6) {
                        bullet("Control works while the phone is within Bluetooth range of the laptop (about 10 m). Seeing the screen works anywhere.")
                        bullet("Click to tap, drag to swipe, the mouse wheel scrolls, right-click is a long press. Typing on the laptop types on the phone.")
                        bullet("Banking and password screens may show black: iOS hides them from screen sharing.")
                        bullet("Sharing stops if you lock the phone. iOS shows a red pill while it's on.")
                    }
                }
            }
            .padding(16)
        }
        .background(GlassBackground())
        .navigationTitle("Control from laptop")
        .navigationBarTitleDisplayMode(.inline)
        .onAppear {
            // hand the pairing to the screen-sharing extension (it can't always read the app's Keychain when sideloaded)
            Handoff.offer(model.pairing)
            status = Handoff.status()
        }
        .onReceive(poll) { _ in status = Handoff.status() }
        .onReceive(NotificationCenter.default.publisher(for: UIScreen.capturedDidChangeNotification)) { _ in
            sharing = UIScreen.main.isCaptured
            status = Handoff.status()
            // the extension has read the pairing by now; don't leave it lying around
            if sharing { DispatchQueue.main.asyncAfter(deadline: .now() + 10) { Handoff.withdraw() } }
            else { Handoff.offer(model.pairing) }
        }
    }

    private func step(_ n: Int, _ title: String, _ text: String, icon: String, link: (String, URL)? = nil) -> some View {
        CardBox {
            HStack(alignment: .top, spacing: 12) {
                Text("\(n)").font(.system(size: 14, weight: .bold, design: .rounded)).foregroundStyle(Theme.onAccent)
                    .frame(width: 26, height: 26).background(Theme.accent, in: Circle())
                VStack(alignment: .leading, spacing: 4) {
                    Label(title, systemImage: icon).font(.system(size: 15, weight: .semibold, design: .rounded))
                    Text(text).font(.system(size: 13, design: .rounded)).foregroundStyle(Theme.dim).fixedSize(horizontal: false, vertical: true)
                    if let link {
                        Link(link.0, destination: link.1).font(.system(size: 13, weight: .semibold, design: .rounded)).padding(.top, 2)
                    }
                }
            }
        }
    }

    private func bullet(_ s: String) -> some View {
        HStack(alignment: .top, spacing: 8) {
            Text("•").foregroundStyle(Theme.accent)
            Text(s).font(.system(size: 13, design: .rounded)).foregroundStyle(Theme.dim).fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// Holds iOS's broadcast picker. Apps can't start a broadcast themselves; only the picker's own button can, so we
/// keep one in the view and press its button from our styled button.
final class BroadcastLauncher {
    let picker: FillingPicker = {
        let v = FillingPicker(frame: CGRect(x: 0, y: 0, width: 50, height: 50))
        v.preferredExtension = BroadcastPicker.extensionID
        v.showsMicrophoneButton = false
        return v
    }()

    func start() {
        for case let b as UIButton in picker.subviews {
            b.sendActions(for: .touchUpInside)
            return
        }
    }
}

/// The picker with its inner button stretched over its whole area once it's laid out.
final class FillingPicker: RPSystemBroadcastPickerView {
    override func layoutSubviews() {
        super.layoutSubviews()
        for case let b as UIButton in subviews { b.frame = bounds }
    }
}

struct BroadcastPicker: UIViewRepresentable {
    let launcher: BroadcastLauncher

    /// The screen-sharing extension's real bundle ID, read from inside the app: sideloading tools often change bundle
    /// IDs when they sign (for a free Apple ID), and a picker pointed at the original name then can't find it.
    static let extensionID: String? = {
        guard let dir = Bundle.main.builtInPlugInsURL,
              let items = try? FileManager.default.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil) else { return nil }
        for url in items where url.pathExtension == "appex" {
            guard let b = Bundle(url: url),
                  let ext = b.object(forInfoDictionaryKey: "NSExtension") as? [String: Any],
                  ext["NSExtensionPointIdentifier"] as? String == "com.apple.broadcast-services-upload" else { continue }
            return b.bundleIdentifier
        }
        return nil
    }()

    func makeUIView(context: Context) -> FillingPicker { launcher.picker }
    func updateUIView(_ v: FillingPicker, context: Context) { v.setNeedsLayout() }
}
