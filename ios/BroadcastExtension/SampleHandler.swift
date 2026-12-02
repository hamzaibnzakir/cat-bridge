import ReplayKit
import CoreImage
import UIKit
import CatBridgeCore

/// Shares the iPhone's screen with the laptop (Control from laptop). iOS runs this when you start a broadcast from
/// Cat Bridge or Control Center. Frames are scaled down and sent as JPEGs to the laptop over Tailscale. The laptop
/// answers each one with "ok", and nothing new is sent until it does, so a slow link drops frames instead of piling
/// them up. Broadcast extensions get about 50 MB of memory, so one small CIContext does all the work and frames
/// are never queued.
@objc(SampleHandler)
final class SampleHandler: RPBroadcastSampleHandler {
    private var task: URLSessionWebSocketTask?
    private let ctx = CIContext(options: [.cacheIntermediates: false, .priorityRequestLow: false])
    private let queue = DispatchQueue(label: "catbridge.broadcast")
    private let colorSpace = CGColorSpace(name: CGColorSpace.sRGB)!
    private var waitingForAck = false
    private var sentSize = false
    private var lastOrientation: UInt32 = 0
    private var lastSent = Date.distantPast
    private var gotAck = false
    private var finished = false
    private var laptopName = "your laptop"

    /// About 12 frames a second at most; the long side is at most this many pixels.
    private let minGap: TimeInterval = 1.0 / 12
    private let maxSide: CGFloat = 1280

    override func broadcastStarted(withSetupInfo setupInfo: [String: NSObject]?) {
        // the shared Keychain first; if this signing setup doesn't allow that, the hand-off the app just made
        let fromKeychain = PairingStore.load()
        guard let pairing = fromKeychain ?? Handoff.take(), let url = BridgeClient(pairing: pairing).phoneScreenURL else {
            fail("Start sharing from the Cat Bridge app (Laptop → Control from laptop), so it can pass on your pairing.")
            return
        }
        laptopName = pairing.name
        Handoff.report("Connecting to \(pairing.name)… (pairing from \(fromKeychain != nil ? "Keychain" : "app"))")
        let t = URLSession.shared.webSocketTask(with: url)
        task = t
        t.resume()
        receive(t)
        // if the laptop never answers, say so instead of sharing into nothing
        queue.asyncAfter(deadline: .now() + 8) { [weak self] in
            guard let self, !self.finished, !self.gotAck else { return }
            self.fail("Couldn't reach your laptop. Check that Tailscale is on and Cat Bridge is running on the laptop.")
        }
    }

    override func broadcastFinished() {
        if !finished { Handoff.report("Stopped sharing") }
        finished = true
        task?.send(.string("bye")) { _ in }
        task?.cancel(with: .normalClosure, reason: nil)
        task = nil
    }

    override func processSampleBuffer(_ sampleBuffer: CMSampleBuffer, with type: RPSampleBufferType) {
        guard type == .video, !finished, let task else { return }
        let now = Date()
        // one frame in flight at a time, and not faster than the cap
        guard !waitingForAck, now.timeIntervalSince(lastSent) >= minGap,
              let pixels = CMSampleBufferGetImageBuffer(sampleBuffer) else { return }

        let w = CVPixelBufferGetWidth(pixels), h = CVPixelBufferGetHeight(pixels)
        if !sentSize {
            // native orientation pixels, and how many pixels make a point (every iPhone over 1000 px wide is @3x)
            let scale = min(w, h) >= 1000 ? 3.0 : 2.0
            task.send(.string("size \(w) \(h) \(String(format: "%.2f", scale))")) { _ in }
            sentSize = true
        }
        if let o = CMGetAttachment(sampleBuffer, key: RPVideoSampleOrientationKey as CFString, attachmentModeOut: nil) as? NSNumber,
           o.uint32Value != lastOrientation {
            lastOrientation = o.uint32Value
            task.send(.string("orient \(o.uint32Value)")) { _ in }
        }

        // scale down and encode right here, inside an autorelease pool, so nothing big outlives this call
        var jpeg: Data?
        autoreleasepool {
            let k = min(1, maxSide / CGFloat(max(w, h)))
            let img = CIImage(cvPixelBuffer: pixels).transformed(by: CGAffineTransform(scaleX: k, y: k))
            jpeg = ctx.jpegRepresentation(of: img, colorSpace: colorSpace,
                                          options: [CIImageRepresentationOption(rawValue: kCGImageDestinationLossyCompressionQuality as String): 0.55])
        }
        guard let jpeg else { return }
        waitingForAck = true
        lastSent = now
        task.send(.data(jpeg)) { [weak self] error in
            if error != nil { self?.queue.async { self?.connectionLost() } }
        }
    }

    private func receive(_ t: URLSessionWebSocketTask) {
        t.receive { [weak self] result in
            guard let self else { return }
            switch result {
            case .success(.string(let s)):
                if s == "ok" {
                    if !self.gotAck { Handoff.report("Sharing with \(self.laptopName)") }
                    self.waitingForAck = false; self.gotAck = true
                }
                self.receive(t)
            case .success:
                self.receive(t)
            case .failure:
                self.queue.async { self.connectionLost() }
            }
        }
    }

    private func connectionLost() {
        guard !finished else { return }
        fail("Lost the connection to your laptop. Check Tailscale, then share again.")
    }

    private func fail(_ message: String) {
        guard !finished else { return }
        Handoff.report("Stopped: " + message)
        finished = true
        task?.cancel(with: .goingAway, reason: nil)
        task = nil
        finishBroadcastWithError(NSError(domain: "CatBridge", code: 1, userInfo: [NSLocalizedDescriptionKey: message]))
    }
}
