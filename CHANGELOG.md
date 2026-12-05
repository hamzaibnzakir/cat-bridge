# Changelog

## 2.7.0
- **Liquid Glass is now built in: nothing else to install.** The Windhawk and Chrome theme steps are gone; Cat Bridge does it all itself from Cat Center → Liquid Glass:
  - **Glass on every window:** frosted title bars and frames (Acrylic or Mica), rounder corners and a light, accent or no glass edge on File Explorer, Settings, Notepad, Office and most apps, including new windows as they open. Turning it off, or closing Cat Bridge, gives every window its own look back.
  - **A glass taskbar:** a floating, frosted dock in place of the Windows taskbar, with Start, search, Task view, your pinned and open apps (live previews, right-click to pin or close), Wi-Fi, sound and battery, notifications and the clock. Maximised windows stop above it and it steps aside for full-screen apps.
  - **Turn it all on** and **Put everything back** buttons.
- Window previews are frosted glass too.

## 2.6.0
- **Liquid Glass for the whole PC.** A new page in Cat Center walks you through a whole new look, with an Undo at every step:
  - a System Restore point first, as a safety net
  - three new 4K liquid-glass wallpapers (*Aurora*, *Ocean*, *Ember*), dark mode, transparency, and an accent colour taken from the wallpaper
  - a frosted glass taskbar, Start menu, notification centre, File Explorer and Settings app, glass right-click menus and title bars, and rounder corners on every window. These come from Windhawk and its community mods; Cat Center installs Windhawk, shows which mods are in, and switches all of them to their Liquid Glass themes in one click
  - a matching Chrome theme with frosted bars and the wallpaper on the new tab page
- **Cat Bridge in glass.** Cat Center and the iPhone window get Windows 11's real frosted backdrop; cards, buttons, banners, pop-ups, the island's panels and the characters' speech bubbles turn to glass, and the island gets a sheen of light and a refracting rim. Turn it off in Cat Center → Liquid Glass.
- **The iPhone app in Liquid Glass.** Built with the iOS 26 SDK, so tabs and bars use Apple's Liquid Glass, and cards and buttons use the same glass that reacts to your touch. Screens sit on softly lit colour. Older iOS gets frosted glass.

## 2.5.0
- **Face unlock, next level.**
  - **Just look at the camera.** No more turning your head: two anti-spoofing models (MiniFASNet, Apache 2.0) tell a real face from a photo or a phone screen while you sit still. Want the head turn too? Cat Center → Face unlock → *Also ask me to turn my head*.
  - **Works in the dark.** Dark frames are brightened for recognition, and when the room is too dark the edges of the screen light up white at full brightness to light your face, like a selfie flash. The screen goes back to normal afterwards. Turn it off with *Light up the screen in the dark*.
  - **No more "camera stopped capturing".** The camera opens with the faster driver first and reopens itself if it stalls.
  - **No try limit.** It keeps looking until it recognises you. After 45 seconds with nobody in front of the camera it pauses to save power; touch a key or the mouse, or click the new **Scan my face again**, and it's back.
  - Cat Bridge offers a one-click update for the sign-in tile, with no need to type your password again.
- **Heroes join the cat.** Four original heroes with their own powers, and you choose who's on screen (one, several or all) in Cat Center → **Characters** or the tray menu:
  - **Jet**, an armoured flyer with boot thrusters, palm beams and micro-missiles
  - **Zip**, a speedster who leaves afterimages and lightning trails
  - **Warden**, a mystic who levitates, opens portals, casts bolts and raises shields
  - **Boulder**, a strongman with huge leaps, ground-pound shockwaves and thrown rocks
  - Click one to see its powers, send it somewhere else, or start a sparring match. Now and then two heroes spar by themselves, with comic-book POWs. Nobody gets hurt. Turn it off with *Let the heroes spar*.
- **Characters stand on anything flat:** the taskbar line, the tops of your windows, and the cards, images and panels of the page you're reading. They ride along when you move a window and jump from one to another.
- **A livelier cat:** a softly shaded new look; it stretches, washes its paw, hops between windows, pounces on a still pointer, and runs off when the heroes get noisy. Throw it and it flies.
- **A cleaner island:** the cat ears and face are gone. The island now has a fine edge of light and a small breathing light in your accent colour.

## 2.4.4
- **"Share screen with laptop" works when tapped.** iOS's picker button was sized before it had been laid out, so it ended up with no size and taps never reached it. Now the visible button presses the picker's own button, and the picker fills its area after layout.
- The missing-extension warning names Sideloadly's "Remove App Extensions (PlugIns)" option.

## 2.4.3
- **Swipe left and right on the iPhone** with two fingers on the laptop's touchpad (or a tilting wheel). Sideways swipes start near the far side of the screen, so they're long enough to turn a page.
- **Screen sharing finds its extension even when sideloading renames the app.** The Share button now looks up the screen-sharing extension inside the app instead of using a fixed name. If the extension is missing from the install, the screen says so.

## 2.4.2
- **iPhone control is much more precise.** Reports to the phone now go out once per Bluetooth connection interval (15–30 ms), not every 8 ms. Before, a move and a press often arrived together and iOS dropped them. On Windows 11 the laptop also asks the iPhone for its fastest connection. Pointer moves send only the newest position, and reports wait through iOS's short Bluetooth drops instead of getting lost.
- **You can control the phone before its screen is shared.** The iPhone window is always a phone-shaped area that takes the mouse: move over it and watch the pointer on the phone, then click to tap.
- **Screen sharing gets your pairing even when sideloading blocks the shared Keychain.** Start it from Cat Bridge → Laptop → Control from laptop. The app now shows how sharing is going (connecting, sharing, or why it stopped), and the laptop logs it in log.txt.

## 2.4.1
- **Fixes the Windows installer.** The 2.3.1 and 2.4.0 installers were missing the app itself (DynamicIsland.exe), so updating or installing failed with "CreateProcess failed; code 2". A build error had been packaged instead of stopping the build. The build now stops at the first failed step and checks the app is there before packaging.
- Hide-for-a-moment now measures the pointer in the same units as the island, so it reliably waits for the pointer to leave.

## 2.4.0
- **Control your iPhone from the laptop.** The laptop becomes a Bluetooth keyboard and mouse for the iPhone, with no extra hardware. The iPhone shares its screen into a new **iPhone window** (Ctrl + Alt + P):
  - Click to tap, drag to swipe, and the wheel scrolls. Right-click is a long press, and typing goes to the phone (Ctrl = ⌘).
  - Buttons for Home, the app switcher, Notifications, Control Center, Spotlight, Siri, the keyboard, pasting the laptop's clipboard, volume and play.
- **New on the iPhone:** a *Control from laptop* tile with a set-up guide and a **Share screen with laptop** button. It's also in Control Center under Screen Recording.
- **Cat Center → iPhone → Control my iPhone:** checks your Bluetooth can do it, pairs, shows the connection, and adjusts drag distance.
- Credits: phoneuse and windows-ble-hid (both MIT).

## 2.3.1
- **Hide the island for a moment** when it's in the way. Right-click it, press **Ctrl + Alt + J**, or use the new eye button when it's open. It disappears for 10 seconds, then comes back only once your pointer has moved away, so it never reappears over what you're clicking. Choose 5 seconds to 1 minute in Cat Center → Island. It's also in the tray menu.
- A hidden island no longer opens if your pointer passes over the spot where it was.

## 2.3.0
- **Your iPhone is now a mini laptop.** The Remote tab shows the laptop's screen live on top, with the trackpad and keys underneath. Tap the screen to click that spot, hold for a right-click, and pinch or double-tap to zoom. Choose Sharp, Smooth or Data saver. Frames are only sent when the screen changes.
- **You always know when you're being watched:** a purple dot on the island and a pop-up while your iPhone views the screen. Turn it off in Cat Center → iPhone → *Let my iPhone see the screen*.
- **New documentation:** a step-by-step [set-up guide](docs/SETUP.md), a [guide to every feature](docs/FEATURES.md), [troubleshooting](docs/TROUBLESHOOTING.md), and [how it works](docs/HOW-IT-WORKS.md) (architecture, security, the bridge API, every setting). They replace `docs/WINDOWS.md`. The Windows zip now includes the set-up, features and troubleshooting guides.

## 2.2.0
- **Unlock with your iPhone:** Face ID on the iPhone unlocks the locked laptop. Set it up in the iPhone app (Settings), then press Allow in Cat Center after checking the 6-digit code. Or press "Unlock with my iPhone" on the lock screen and tap the alert on your phone.
- **Wake from the iPhone:** the screen turns on from anywhere over Tailscale. Wake-on-LAN works on the same Wi-Fi. A new "stay reachable while plugged in" option keeps the laptop awake.
- **iPhone trackpad and keyboard:** a new Remote tab with the trackpad, typing, shortcut keys, volume and play controls.
- **Share sheet:** "Send to Laptop" from Safari, Photos, Files or any app.
- **Find my laptop:** map location, a loud alarm, and lost mode (a message on screen and on the sign-in tile).
- **Copy text from anything on screen** (Ctrl + Alt + T) and **screenshots to the shelf** (Ctrl + Alt + S, plus Win + Shift + S).
- **AirPods and Bluetooth battery** and **download progress** in the pill.
- **One focus for both devices:** quiet banners during focus, follow your iPhone's Focus, tap the iPhone to turn its Focus on. Pomodoro and weekly stats in Cat Center and on the iPhone.
- Shopify is now an ordinary notification: the separate page, widget and sale cards are gone.
- After updating, Cat Bridge offers to refresh the Cat Face sign-in tile (one admin prompt).

## 2.1.0
- **Windows installer:** `DynamicIsland-Setup.exe` installs Cat Bridge for your account (no admin needed). It adds Start menu shortcuts for Cat Bridge and Cat Center, and can start with Windows. It also installs .NET 8 for you if it's missing.
- **Automatic updates** from GitHub Releases, in Cat Center → General → Updates (choose Automatic, Ask me or Off). Downloads are checked against GitHub's SHA-256 before installing, and the app restarts by itself.
- **Clean uninstall:** puts the taskbar back, removes Cat Face sign-in (one admin prompt), and asks before deleting your settings.
- The app now has its own icon.

## 2.0.1
- iPhone: fixed "App Transport Security policy requires a secure connection" when connecting to the laptop's Tailscale address.

## 2.0.0
- **Cat Center:** a desktop app for every setting, with a responsive layout and smooth two-finger scrolling.
- **Island taskbar:** hide the Windows taskbar. The island adds a dock with live previews, an app launcher with search, background apps, and an attention glow.
- **Mac-style banners** for iPhone and Windows notifications, plus **Shopify sale cards** with a daily total.
- **Native iPhone app** (SwiftUI) over Tailscale with Shortcuts actions. Laptop alerts arrive via Bark.
- **Sign-in screen summary** on the Cat Face tile.

## 1.x
- 1.7: notifications both ways (Web Push PWA).
- 1.6: Cat Bridge over Tailscale.
- 1.5: Cat Face on the Windows sign-in screen.
- 1.4: face unlock.
- 1.3: cat redesign and desktop cat.
- 1.0–1.2: Dynamic Island with lyrics, mixer, notifications, shelf and monitors.
