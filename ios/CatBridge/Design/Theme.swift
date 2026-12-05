import SwiftUI

/// Cat Bridge look: liquid glass over deep, softly lit colour, with a warm peach accent (matches the laptop).
enum Theme {
    static let bg = Color(red: 0.055, green: 0.055, blue: 0.063)
    /// Glass panes: light, see-through white over the coloured background.
    static let card = Color.white.opacity(0.075)
    static let cardHi = Color.white.opacity(0.13)
    static let edge = Color.white.opacity(0.12)
    static let accent = Color(red: 1.0, green: 0.70, blue: 0.48)
    static let onAccent = Color(red: 0.1, green: 0.06, blue: 0.03)
    static let dim = Color.white.opacity(0.58)
    static let faint = Color.white.opacity(0.35)
    static let green = Color(red: 0.19, green: 0.82, blue: 0.35)
    static let red = Color(red: 1.0, green: 0.36, blue: 0.33)
    static let yellow = Color(red: 1.0, green: 0.84, blue: 0.04)
    static let blue = Color(red: 0.25, green: 0.6, blue: 1.0)
    static let purple = Color(red: 0.75, green: 0.35, blue: 0.95)
}

/// The backdrop every screen sits on: deep graphite lit by soft blooms of colour, so the glass has
/// something to bend and catch.
struct GlassBackground: View {
    var body: some View {
        ZStack {
            Theme.bg
            Circle().fill(Theme.accent.opacity(0.32)).frame(width: 440, height: 440).blur(radius: 120).offset(x: -150, y: -320)
            Circle().fill(Theme.purple.opacity(0.30)).frame(width: 400, height: 400).blur(radius: 130).offset(x: 170, y: 30)
            Circle().fill(Theme.blue.opacity(0.26)).frame(width: 380, height: 380).blur(radius: 120).offset(x: -130, y: 400)
        }
        .drawingGroup()
        .ignoresSafeArea()
    }
}

/// The bright rim glass shows where light catches its edge.
let glassRim = LinearGradient(colors: [.white.opacity(0.38), .white.opacity(0.06), .white.opacity(0.03), .white.opacity(0.16)],
                              startPoint: .topLeading, endPoint: .bottomTrailing)

extension View {
    /// Liquid glass: Apple's own material on iOS 26 (it refracts, reacts to touch and adapts its tint); a frosted
    /// pane with a refracting rim on earlier versions.
    @ViewBuilder
    func glassCard(_ radius: CGFloat, tint: Color? = nil, interactive: Bool = false) -> some View {
        let shape = RoundedRectangle(cornerRadius: radius, style: .continuous)
        #if compiler(>=6.2)
        if #available(iOS 26.0, *) {
            switch (tint, interactive) {
            case let (t?, true): self.glassEffect(.regular.tint(t).interactive(), in: shape)
            case let (t?, false): self.glassEffect(.regular.tint(t), in: shape)
            case (nil, true): self.glassEffect(.regular.interactive(), in: shape)
            case (nil, false): self.glassEffect(.regular, in: shape)
            }
        } else {
            legacyGlass(shape, tint: tint)
        }
        #else
        legacyGlass(shape, tint: tint)
        #endif
    }

    /// Same as glassCard, for capsules (toasts, pills).
    @ViewBuilder
    func glassCapsule() -> some View {
        #if compiler(>=6.2)
        if #available(iOS 26.0, *) {
            self.glassEffect(.regular, in: Capsule())
        } else {
            self.background(.ultraThinMaterial, in: Capsule()).overlay(Capsule().stroke(glassRim, lineWidth: 1))
        }
        #else
        self.background(.ultraThinMaterial, in: Capsule()).overlay(Capsule().stroke(glassRim, lineWidth: 1))
        #endif
    }

    @ViewBuilder
    private func legacyGlass(_ shape: RoundedRectangle, tint: Color?) -> some View {
        if let tint {
            self.background(tint, in: shape).overlay(shape.stroke(glassRim, lineWidth: 1))
        } else {
            self.background(.ultraThinMaterial, in: shape)
                .overlay(shape.fill(LinearGradient(colors: [.white.opacity(0.06), .clear], startPoint: .top, endPoint: .center)).allowsHitTesting(false))
                .overlay(shape.stroke(glassRim, lineWidth: 1))
        }
    }
}

struct CardBox<Content: View>: View {
    var padding: CGFloat = 16
    @ViewBuilder var content: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 12) { content }
            .padding(padding)
            .frame(maxWidth: .infinity, alignment: .leading)
            .glassCard(22)
    }
}

struct SectionTitle: View {
    let text: String
    var body: some View {
        Text(text.uppercased())
            .font(.system(size: 12, weight: .semibold, design: .rounded))
            .foregroundStyle(Theme.dim)
            .padding(.leading, 4)
            .padding(.top, 8)
    }
}

/// Big rounded action tile (icon + label).
struct ActionTile: View {
    let icon: String
    let label: String
    var tint: Color = Theme.accent
    var action: () -> Void

    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 10) {
                Image(systemName: icon)
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundStyle(tint)
                    .frame(width: 36, height: 36)
                    .background(tint.opacity(0.15), in: RoundedRectangle(cornerRadius: 11, style: .continuous))
                Text(label)
                    .font(.system(size: 15, weight: .semibold, design: .rounded))
                    .foregroundStyle(.white)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .padding(14)
            .frame(maxWidth: .infinity, alignment: .leading)
            .glassCard(20, interactive: true)
        }
        .buttonStyle(PressStyle())
    }
}

struct PressStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .scaleEffect(configuration.isPressed ? 0.96 : 1)
            .opacity(configuration.isPressed ? 0.85 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.7), value: configuration.isPressed)
    }
}

struct PrimaryButton: View {
    let title: String
    var icon: String? = nil
    var action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 8) {
                if let icon { Image(systemName: icon) }
                Text(title)
            }
            .font(.system(size: 16, weight: .semibold, design: .rounded))
            .foregroundStyle(Theme.onAccent)
            .frame(maxWidth: .infinity)
            .padding(.vertical, 14)
            .glassCard(16, tint: Theme.accent, interactive: true)
        }
        .buttonStyle(PressStyle())
    }
}

struct SecondaryButton: View {
    let title: String
    var icon: String? = nil
    var action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 8) {
                if let icon { Image(systemName: icon) }
                Text(title).lineLimit(1).minimumScaleFactor(0.8)
            }
            .font(.system(size: 15, weight: .semibold, design: .rounded))
            .foregroundStyle(.white)
            .frame(maxWidth: .infinity)
            .padding(.vertical, 13)
            .glassCard(15, interactive: true)
        }
        .buttonStyle(PressStyle())
    }
}

struct StatusPill: View {
    let text: String
    let color: Color
    var body: some View {
        HStack(spacing: 6) {
            Circle().fill(color).frame(width: 7, height: 7)
            Text(text).font(.system(size: 13, weight: .semibold, design: .rounded))
        }
        .padding(.horizontal, 10).padding(.vertical, 5)
        .background(color.opacity(0.14), in: Capsule())
        .foregroundStyle(color)
    }
}

/// Little ring used for battery.
struct RingView: View {
    let value: Double
    var color: Color = Theme.accent
    var lineWidth: CGFloat = 6
    var body: some View {
        ZStack {
            Circle().stroke(Color.white.opacity(0.1), lineWidth: lineWidth)
            Circle().trim(from: 0, to: max(0.001, min(1, value)))
                .stroke(color, style: StrokeStyle(lineWidth: lineWidth, lineCap: .round))
                .rotationEffect(.degrees(-90))
                .animation(.spring(response: 0.6, dampingFraction: 0.8), value: value)
        }
    }
}

struct ToastView: View {
    let toast: AppModel.Toast
    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: toast.isError ? "exclamationmark.triangle.fill" : "checkmark.circle.fill")
                .foregroundStyle(toast.isError ? Theme.red : Theme.green)
            Text(toast.text)
                .font(.system(size: 14, weight: .semibold, design: .rounded))
                .foregroundStyle(.white)
                .lineLimit(3)
        }
        .padding(.horizontal, 16).padding(.vertical, 12)
        .glassCapsule()
        .shadow(color: .black.opacity(0.4), radius: 16, y: 6)
        .padding(.horizontal, 20)
    }
}

struct ShareSheet: UIViewControllerRepresentable {
    let items: [Any]
    func makeUIViewController(context: Context) -> UIActivityViewController { UIActivityViewController(activityItems: items, applicationActivities: nil) }
    func updateUIViewController(_ vc: UIActivityViewController, context: Context) {}
}
