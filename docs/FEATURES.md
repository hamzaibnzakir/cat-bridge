# Everything Cat Bridge does

A guide to every feature on the laptop and the iPhone, and how to use it. To install and set things up, see **[SETUP.md](SETUP.md)** first.

**On the laptop**
- [The island](#the-island)
- [Controls](#controls)
- [The island as your taskbar](#the-island-as-your-taskbar)
- [Mac-style notifications](#mac-style-notifications)
- [Liquid Glass for the whole PC](#liquid-glass-for-the-whole-pc)
- [Desktop characters: the cat and the heroes](#desktop-characters-the-cat-and-the-heroes)
- [Focus](#focus)
- [Copy text from the screen and screenshots](#copy-text-from-the-screen-and-screenshots)
- [Shelf and clipboard](#shelf-and-clipboard)
- [Bluetooth batteries and downloads](#bluetooth-batteries-and-downloads)
- [Server monitors](#server-monitors)
- [Cat Face sign-in](#cat-face-sign-in)
- [Control your iPhone from the laptop](#control-your-iphone-from-the-laptop)
- [Cat Center](#cat-center)

**On the iPhone**
- [The Laptop tab](#the-laptop-tab)
- [Unlock with Face ID](#unlock-the-laptop-with-face-id)
- [Wake the laptop](#wake-the-laptop)
- [Control from laptop](#control-from-laptop)
- [The Remote tab: your mini laptop](#the-remote-tab-your-mini-laptop)
- [Find my laptop](#find-my-laptop)
- [The Alerts tab](#the-alerts-tab)
- [The Files tab](#the-files-tab)
- [Share sheet](#share-sheet)
- [Shortcuts actions](#shortcuts-actions)
- [Settings tab](#settings-tab)

---

# On the laptop

## The island

A black pill at the top-centre of your screen, always on top, with a fine edge of light and a small glowing light in your accent colour.

- **At rest** it's a small notch with a softly breathing light, which brightens as your pointer comes near.
- **While music plays** the pill widens to show the album art, the current **lyric line** (synced to the song) and a visualizer that moves with the real audio. This works with Spotify, YouTube and SoundCloud in Chrome or Edge, Apple Music, VLC, and anything else that shows up in Windows' media controls.
- **Live activities** are short pop-ups for things that just happened:
  - volume and brightness changes
  - charger plugged in or out
  - Wi-Fi connecting
  - **camera or microphone** turning on, with privacy dots while they're in use
  - timers ending, downloads finishing, Bluetooth devices connecting
  - new notifications
- **Open it** by resting your pointer on it for a moment, or clicking it. You get the **home**: a row of widgets you can tap for a full page, with a back arrow to return.

**Widgets** (choose which show, and their order, in Cat Center → Island):

| Widget | What it shows |
|---|---|
| **Now playing** | Artwork, title, artist, the lyric, play/pause, next, previous, a seek bar |
| **iPhone** | Your phone's battery and charging, its Focus, and buttons to ring it or send it your clipboard |
| **System** | CPU, memory, GPU, disk, network speed |
| **Battery** | Laptop battery, time remaining, power mode, plus Bluetooth device batteries |
| **Sound** | Output device switcher and a **per-app volume mixer** |
| **Alerts** | Recent notifications from Windows and your iPhone |
| **Timer** | Focus/Pomodoro timer and today's total |
| **Shelf** | Files and clips parked for later (see [Shelf](#shelf-and-clipboard)) |
| **Servers** | Status of anything you monitor (see [Server monitors](#server-monitors)) |

It hides during full-screen games, videos and presentations if you turn on *Hide in full screen*.

**In the way?** Right-click the island (or press **Ctrl + Alt + J**, or the eye button when it's open) and it disappears for 10 seconds, so you can click whatever is underneath. It only comes back once your pointer has moved away from that spot, so it never pops up under your click. Change the time (5 s to 1 min) in Cat Center → Island.

## Controls

| Action | What it does |
|---|---|
| Rest the pointer on the island | Opens it. It shrinks back shortly after you move away |
| Click the pill | Opens it right away |
| Pin button (top-right when open) | Keeps it open. It releases itself after 60 seconds away |
| Swipe left or right on the island (two fingers) | Previous or next track |
| Scroll on the island | Volume up or down |
| Middle-click | Play or pause |
| Drag files onto the island | Put them on the Shelf |
| `Ctrl + Alt + Space` | Open and pin, or unpin |
| `Ctrl + Alt + A` | Search and open apps |
| `Ctrl + Alt + C` | Open Cat Center |
| `Ctrl + Alt + T` | Copy text from anything on screen |
| `Ctrl + Alt + S` | Screenshot to the Shelf |
| Right-click the island, or the eye button when it's open | Hide it for 10 seconds so you can click what's underneath |
| `Ctrl + Alt + J` | Hide it for 10 seconds |
| `Ctrl + Alt + P` | Open the iPhone window (control your iPhone) |
| `Ctrl + Alt + H` | Hide or show the island (stays hidden until you press it again) |
| Tray icon | Double-click for Cat Center; right-click for pin, hide, iPhone, face unlock, settings, exit |

## The island as your taskbar

Turn on Cat Center → **Apps and taskbar** → **Hide the Windows taskbar**, and the island takes over the taskbar's job.

**The dock** sits at the top of the island's home. It shows your pinned apps and every open app. A dot marks apps that are running; a longer accent bar marks the one in front.
- **Click** an app to switch to it. Click the app that's already in front to minimise it. If it has several windows, clicking cycles through them.
- **Hover** for a **live preview** of the window.
- **Right-click** for its list of windows, *New window*, *Pin* or *Unpin*, *Move left* or *right*, *Minimise all* and *Close*.
- **Middle-click** opens a new window of that app.

**Attention:** when an app wants you (its taskbar button would normally flash), its icon glows orange and the island shows a pop-up you can click.

**The Apps page** (the grid button in the dock, or `Ctrl + Alt + A`):
- **Search** every installed app, Microsoft Store apps included. Type and press Enter.
- **Pinned** and **recent** apps.
- **Open windows**, with minimise and close buttons.
- **Running in the background:** apps with no window, like Discord, Tailscale or OneDrive, with **Open** and **Quit** (and **Force quit** if one won't close).
- **Windows buttons:** Start, Task view, Desktop, Notification centre, Quick settings, **Tray icons** (shows the real taskbar for a moment), and Show or Hide taskbar.

**Safe by design:**
- The taskbar comes back when you switch this off, when Cat Bridge exits, and even if it crashes. If it ever stays hidden, run **Restore taskbar.cmd** from the app folder.
- The Windows key, Alt + Tab and Win + D keep working.
- Windows only gives the small tray icons to Explorer, so they can't be drawn inside the island. That's what the **Tray icons** button is for.

## Mac-style notifications

- **Banners** drop in at the top-right of the screen like on a Mac (or under the island; choose in Cat Center → Notifications). Your iPhone's notifications always show; Windows notifications can too.
  - They stack, and stay put while your pointer is on them.
  - Close one with ×, by dragging it, or with a two-finger swipe to the right.
  - Hover to see actions: **Copy**, **Open**, and **Copy code 482913** when the message contains a one-time code.
- **Every app is treated the same:** WhatsApp, Shopify, Mail, Messages… each banner shows the app's name, the title and the text.
- **During focus,** banners wait quietly in Alerts, and you get one summary when focus ends.
- **On the sign-in screen,** the Cat Face tile shows a short summary such as *3 new notifications (WhatsApp, Mail)*. Choose **Off**, **Counts** or **Details** in Cat Center → Notifications.
- **Hide Windows' own pop-ups** (optional): *Suppress native notifications* removes each one from Windows' notification centre after the island has shown it.

## Liquid Glass for the whole PC

A whole new look for Windows: frosted, see-through glass with light catching the edges, rounder corners, and a matching wallpaper. Set it up in Cat Center → **Liquid Glass**, step by step. Every step has an **Undo**.

1. **Safety net.** Make a System Restore point, so Windows can always roll back to before Liquid Glass.
2. **Wallpaper and colours.** Pick a wallpaper (*Aurora*, *Ocean* or *Ember*) and press **Apply**. Windows switches to dark mode (the glass themes are made for it), turns transparency effects on, and takes its accent colour from the wallpaper. No admin rights needed.
3. **Taskbar, Start, File Explorer and corners.** These use **Windhawk**, a free, open-source tool that restyles Windows. Cat Center installs it for you. Then, in Windhawk, install each mod on the list (*Explore* → search the name → *Install*; Cat Center's **Copy** button puts the name on your clipboard). Cat Center sees each one as you go. Press **Apply Liquid Glass to installed mods** and it picks the glass theme in all of them at once.

   | Mod | What it does | |
   |---|---|---|
   | Windows 11 Taskbar Styler | Floating frosted taskbar, glass previews, Alt-Tab, volume and brightness pop-ups | Essential |
   | Windows 11 Start Menu Styler | Frosted Start menu (Windows 11 24H2 or later) | Essential |
   | Windows 11 Notification Center Styler | Glass notification centre and quick settings | Essential |
   | Windows 11 File Explorer Styler | Liquid glass File Explorer with blur | Essential |
   | Translucent Windows | Frosted title bars, right-click menus and classic apps | Essential |
   | Custom Window Corner Radius | Rounder corners on every window | Essential |
   | Windows 11 Settings Styler | See-through Settings app | Extra |
   | Rounded Selection Rectangle | Soft rounded box when you drag-select | Extra |
   | Monitor Rounded Edges | Rounds the corners of the screen itself | Extra |

4. **Chrome.** Chrome draws its own window, so no tool can make it see-through, but **Add to Chrome** gives it a matching frosted theme with the wallpaper on the new tab page. Chrome opens its Extensions page and the theme folder: turn on *Developer mode*, click *Load unpacked*, and choose that folder. (Edge works the same way.)
5. **Cat Bridge.** Cat Center and the iPhone window get a real frosted backdrop, and cards, buttons, banners, pop-ups and speech bubbles turn to glass. Needs Windows 11 22H2 or later with transparency on.

**Good to know**
- Apps built on Chromium or Electron (Chrome, Edge, Discord, VS Code, WhatsApp) keep their own look. Newer Store apps already use Windows' own frosted background once dark mode and transparency are on.
- **Energy saver turns all transparency off** in Windows. The glass comes back when it's off.
- Windhawk mods are made by the community. A big Windows update can break one until its author updates it; Windhawk's tray menu has a *Safe mode*, and Cat Center's **Undo** puts everything back.
- The glass themes are made for dark mode.

## Desktop characters: the cat and the heroes

Little characters that live on your desktop. Turn on the cat, any of the heroes, or all of them together, in Cat Center → **Characters** (or the tray menu → *Heroes*).

**Where they live:** on anything flat. The taskbar line, the **tops of your windows**, and the **cards, images and panels** of the page or app you're using. They ride along when you drag a window, jump from one to another, and drop to the next ledge down when a window closes or a page scrolls. To keep them on the taskbar line only, turn off *Walk on windows and web pages*.

**They never get in your way.** They never take keyboard focus, clicks pass straight through them, and they fade when your pointer passes over. They hide during full-screen videos and games.

**To play with one,** rest your pointer on it for a moment, then:
- **Click** it for its menu.
- **Drag** it and let go to **throw** it. Flyers catch themselves in mid-air.

### The cat
- It wanders, sits, stretches, washes its paw, swishes its tail and naps. It hops between windows and cards.
- Hold the pointer still just above it and it may **pounce** on it.
- **Click** for a menu: *Focus 25 min*, *Play / pause*, *Open island*, *Find my iPhone*, *Nap 30 min* (do not disturb).
- **Drop files** on it to put them on the Shelf.
- **On its own** it reminds you to stretch after 50 minutes of unbroken work (change or turn off in Cat Center → Characters), cheers when a focus timer ends, perks up for notifications, asks for the charger when the battery is low, sleeps when you step away and says welcome back. It **meows** when your iPhone taps *Meow*.
- When the heroes get noisy, it jumps and runs off, then watches from a safe distance.
- **Coats:** ginger, black, white or grey.

### The heroes
Four original heroes, each with their own powers:

| Hero | Powers |
| --- | --- |
| **Jet**, armoured flyer | Flies on boot thrusters, hovers, fires palm beams and micro-missiles, does loops |
| **Zip**, speedster | Runs faster than you can see, leaving afterimages and a lightning trail; throws lightning; dodges |
| **Warden**, mystic | Levitates cross-legged, steps through portals, casts arcane bolts, raises shields |
| **Boulder**, strongman | Huge leaps, ground-pound shockwaves that make everyone nearby jump, throws rocks |

- **Click** a hero for *Show me your powers*, *Spar with…* another hero, *Go somewhere else* or *Send home*.
- **Sparring:** now and then (while you're at the computer) two heroes have a friendly fight with comic-book POWs, then a winner's pose and a dizzy loser. Nobody gets hurt. Start one any time from a hero's menu, or turn them off with *Let the heroes spar*.
- They wave at each other and at the cat, sit on window edges with their legs dangling, and nap when you step away.

## Focus

- **Start focus** from the island's Timer widget, the cat's menu, Cat Center, or the iPhone app (*Focus 25*).
- While focused, banners wait quietly and the cat stays calm. You get a summary at the end.
- **Your iPhone's Focus** can put the laptop in focus too, and can start a Pomodoro timer (needs the *Update Laptop* automation, [SETUP step 9](SETUP.md#9-battery-charging-and-focus-from-the-iphone-optional)).
- **Starting focus on the laptop** can turn on your iPhone's Focus, via Bark and your *Cat Focus On* shortcut.
- **Stats:** Cat Center → Focus and the iPhone's Laptop tab show today's focus time, the week, and your streak.

## Copy text from the screen and screenshots

- **`Ctrl + Alt + T`**: the screen dims; drag a box over anything, such as a paused video, an image, a PDF or an app that won't let you select text. The text is copied. It uses Windows' built-in OCR and works offline.
- **`Ctrl + Alt + S`**: drag a box to take a screenshot. It's saved to `Pictures\Screenshots\Cat Bridge`, copied to the clipboard, and put on the Shelf.
- Screenshots you take with **Win + Shift + S** land on the Shelf too.

## Shelf and clipboard

- **The Shelf** is a parking spot for files. Drop files on the island or the cat, take a screenshot, or send files from your iPhone, and they wait there. Drag them back out to any app. Your iPhone can download them from its **Files** tab.
- **Clipboard history** keeps your recent copies (in memory only, never saved to disk). Content that password managers mark as private is skipped. Click a clip and it pastes into the app you were using.
- **Clipboard to the iPhone:** the iPhone widget's *Send clipboard* button, or Cat Center → iPhone → **Send clipboard**, sends it via Bark.

## Bluetooth batteries and downloads

- **Bluetooth:** when AirPods or other Bluetooth devices connect, the pill shows their battery. You get a warning at 15%. Their levels also show in the Battery widget.
- **Downloads:** while a browser downloads to your Downloads folder, the pill shows progress and speed, with a pop-up when it finishes. You can also have finished downloads put on the Shelf.

## Server monitors

The **Servers** widget checks things you care about every 30 seconds:
- **tcp** checks that a host and port accept connections (for example SSH on your VPS).
- **http** checks that a URL answers without a server error.

You get a banner (and a Bark alert on your iPhone) when something goes down, and again when it comes back. Add them in Cat Center → **Servers**. A status URL that returns JSON can also be shown as rows of green, yellow and red dots; see [HOW-IT-WORKS.md](HOW-IT-WORKS.md#settings-reference).

## Cat Face sign-in

Face recognition for the real Windows lock and sign-in screens, using a normal webcam. Set-up is in [SETUP step 10](SETUP.md#10-face-sign-in-on-windows-cat-face-optional).

**How a sign-in works:** just look at the camera.
1. **Recognition.** The camera finds your face and compares it with your saved one. In testing, the same person scored 0.83–0.98 and other people 0.32 or lower; the match threshold is 0.42.
2. **Liveness, without moving.** Two small anti-spoofing models check that it's a real face and not a photo or a phone screen. In testing, real faces scored 1.0 and printed or on-screen photos 0.23 or lower. No head turn needed. (Want the extra check anyway? Turn on *Also ask me to turn my head* in Cat Center → Face unlock.)
3. **Signed in.** Windows receives your password, which is only released after your face passes.

**In the dark** a webcam can't see you (Windows Hello cameras have their own infrared light; ordinary webcams don't). So when the room is dark, Cat Face turns the edges of the screen white at full brightness to light your face, like a selfie flash, and brightens the picture. The middle of the screen stays clear, so you can still see the tile and type. The screen goes back to normal afterwards. Turn this off with *Light up the screen in the dark*. In near-total darkness it falls back to the head turn.

**No try limit.** It keeps looking until it recognises you. If nobody is in front of the camera for 45 seconds (or after 4 minutes), it pauses to save power and the tile says so; touch any key or the mouse, or click **Scan my face again**, and it starts again. **Use my password instead** is always there.

**Faster start:** the camera opens with the quickest driver first, and if the camera stalls it reopens it by itself instead of giving up.

**Also on the tile:**
- **Unlock with my iPhone**: sends an alert to your phone; approve it with Face ID.
- A one-line notification summary, if you turned that on.
- Your **lost mode** message, if lost mode is on.

**Privacy:** what's saved is 11 sets of numbers describing your face, not photos. They're encrypted with Windows DPAPI in `C:\ProgramData\DynamicIsland\FaceId`, readable only by you, Administrators and SYSTEM. Nothing is uploaded. **Delete my face data** in Cat Center removes them.

**Security:** good against someone sitting at your PC or holding up a photo or a phone screen. A normal webcam can't match Windows Hello's infrared camera: a very good replay or a realistic mask could still fool it. Keep a strong password.

## Control your iPhone from the laptop

The laptop becomes a **Bluetooth keyboard and mouse** for your iPhone, and the iPhone shares its screen with the laptop, so you can use the phone from your desk in the **iPhone window** (**Ctrl + Alt + P**, or the tray menu). Set-up: [SETUP step 16](SETUP.md#16-control-your-iphone-from-the-laptop-optional).

| On the laptop | On the iPhone |
|---|---|
| Move the mouse over the phone | The AssistiveTouch pointer follows |
| Click | Tap that spot |
| Click and drag | Swipe (scroll lists, move between pages, pull down to refresh) |
| Mouse wheel | Scroll, as a slow swipe that doesn't fling |
| Right-click | Long press (context menus, rearranging icons) |
| Type | Types on the phone. Ctrl and the Windows key are ⌘, so Ctrl + C, Ctrl + V and Ctrl + A work |

**Buttons under the phone:**
- **Home**, **App switcher**, **Notifications** and **Control Center**
- **Spotlight**, **Siri**, and show or hide the **on-screen keyboard**
- **Type the laptop's clipboard** on the phone
- **Volume** and **Play/Pause**

**Good to know**
- **How it works:** the laptop publishes a standard Bluetooth LE keyboard-and-mouse service (HID over GATT), so the iPhone needs no special app to be controlled. AssistiveTouch makes iOS show a pointer the laptop can place on an exact spot.
- **Range:** control works while the phone is within Bluetooth range (about 10 m). Seeing the screen works anywhere over Tailscale.
- **Bluetooth support:** the laptop's Bluetooth must support the "LE peripheral role". Cat Center checks this for you. Most built-in Intel Bluetooth does; some old USB dongles don't.
- **Screen sharing on the iPhone:** it uses the iPhone's own screen broadcast, the same feature screen-recording apps use. iOS shows a red pill while it's on, and it stops when the phone locks. Apps that hide their content from recordings (banking, passwords) show black.
- **Drag distance:** if swipes go too far or not far enough, change *Drag distance* in Cat Center → iPhone. It depends on the phone's AssistiveTouch *Tracking Speed*.

## Cat Center

The settings app. Open it with **Ctrl + Alt + C**, by double-clicking the tray icon, or from the island's Apps page. Every setting is here, so you never have to edit a file.

| Page | What's on it |
|---|---|
| **Home** | Laptop, iPhone and Bluetooth batteries; recent notifications; Cat Bridge status; open apps; quick actions |
| **Apps and taskbar** | Hide the taskbar, dock previews, pinned apps |
| **Notifications** | Notification access, banner position and duration, which banners show, lock-screen summary |
| **iPhone** | Tailscale address, port, firewall, pairing QR code, *Stay reachable*, *Let my iPhone see the screen*, *Control my iPhone*, Find my laptop (location, lost mode, alarm test), Bark set-up and encryption, unlock requests |
| **Focus** | Pomodoro length, silence banners, follow the iPhone's Focus, the Focus shortcut names, stats |
| **Island** | Widgets and their order, accent colour, lyrics, pop-ups, timings, gestures |
| **Liquid Glass** | The whole-PC glass setup: restore point, wallpaper and colours, Windhawk and its glass themes, Chrome theme, Cat Bridge in glass |
| **Characters** | The cat (on or off, coat, stretch reminders), the heroes, walking on windows and web pages, sparring |
| **Files and clipboard** | Shelf, screenshots, downloads, clipboard history |
| **Face unlock** | Set up, test, sign-in screen, delete face data |
| **Servers** | Monitors and the status URL |
| **General** | Start with Windows, updates, the settings file |

The window can be resized freely. On narrow widths the sidebar shrinks to icons, tiles reflow and text wraps, so nothing overlaps. Two-finger scrolling is smooth everywhere.

---

# On the iPhone

The **Cat Bridge** app has five tabs: **Laptop**, **Remote**, **Alerts**, **Files** and **Settings**. It talks to the laptop directly over Tailscale, so it works anywhere your phone has internet.

## The Laptop tab

- **Status:** the laptop's name, whether it's reachable, and when it was last seen.
- **Rings** for the laptop's battery (and charging) and today's focus.
- **Now playing** on the laptop, with play/pause, next and previous.
- **Action tiles:**

| Tile | What it does |
|---|---|
| **Focus 25** / **Stop** | Starts or stops a 25-minute focus timer on the laptop |
| **Unlock laptop** | Face ID on the phone, then the laptop unlocks |
| **Wake laptop** | Turns the laptop's screen on |
| **Find laptop** | Opens [Find my laptop](#find-my-laptop) |
| **Lock laptop** | Locks Windows straight away |
| **Meow** | The desktop cat meows. Handy for checking it's connected |

- **Focus card:** today's focus time, this week, and your streak.
- **Clipboard:** send your iPhone's clipboard to the laptop, or fetch the laptop's.
- **Open a link** on the laptop.

## Unlock the laptop with Face ID

Tap **Unlock laptop**, look at your phone, and the locked laptop unlocks. You can also start from the laptop: on the lock screen choose the cat, press **Unlock with my iPhone**, and approve the alert on your phone.

What happens behind the scenes:
1. The laptop's lock screen makes a one-time random challenge.
2. Your iPhone signs it with a key kept in its **Secure Enclave**. The key can't be copied off the phone, and only works after Face ID.
3. The lock screen checks the signature itself against your registered phones, which only Administrators can change, and then signs you in.

It works while you're signed in and the PC is locked. After a restart, sign in once with Cat Face or your password. Set-up: [SETUP step 11](SETUP.md#11-unlock-the-laptop-with-your-iphones-face-id-optional).

## Wake the laptop

**Wake laptop** turns the laptop's screen on over Tailscale. If the laptop is asleep and you're on the same Wi-Fi, it also sends a Wake-on-LAN packet. Keep the laptop reachable with *Stay reachable while plugged in*. See [SETUP step 12](SETUP.md#12-waking-the-laptop-and-keeping-it-reachable-optional).

## Control from laptop

The **Control from laptop** tile on the Laptop tab sets up the reverse of the Remote tab: using this iPhone from the laptop.
- **Share screen with laptop** starts the iPhone's screen broadcast to the laptop. iOS asks you to confirm and counts down from 3. You can also start it from Control Center: hold **Screen Recording** and choose **Cat Bridge**.
- A four-step guide for the one-time set-up: turn it on in Cat Center, pair the laptop in Bluetooth settings, turn on AssistiveTouch, then share the screen.

## The Remote tab: your mini laptop

The Remote tab turns your iPhone into a small laptop: **the laptop's screen, live, on top**, and the trackpad and keys underneath.

**The live screen**
- Shows the laptop's main screen as it happens, pointer included. It works anywhere over Tailscale.
- **Tap** the picture to click exactly that spot. **Hold** for a right-click there.
- **Pinch** or **double-tap** to zoom in on small text; drag to look around while zoomed. Double-tap again to zoom out.
- **Quality** (the sliders button, top left):
  - **Sharp**: the clearest picture, for Wi-Fi.
  - **Smooth**: more frames per second.
  - **Data saver**: for mobile data.
- The status line shows the frame rate. The laptop only sends a new picture when something on screen changes, so a still screen uses almost no data.
- **Hide the screen** with the display button (top right) to use only the trackpad.
- If the laptop is locked, it says so, with an **Unlock with Face ID** button.
- **On the laptop**, while your iPhone is watching:
  - a **purple dot** shows on the island
  - a pop-up appears when viewing starts
  
  To turn screen viewing off, use Cat Center → iPhone → **Let my iPhone see the screen**.

**The trackpad and keyboard**

| Gesture | What it does |
|---|---|
| Move one finger | Moves the pointer |
| Tap | Left click (tap twice quickly to double-click) |
| Two-finger tap | Right click |
| Two-finger drag | Scroll (up, down and sideways) |
| Hold, then move | Drag (click and hold) |

- **Left click** and **Right click** buttons under the pad.
- **Keyboard:** tap the keyboard button and type with the iPhone keyboard; text appears on the laptop.
- **Keys:** Esc, Tab, Enter, Backspace, the arrows, the Windows key, F5, and shortcuts: **Copy**, **Paste**, **Undo**, **Switch app** (Alt + Tab), **Desktop** (Win + D), **Zoom +** and **Zoom −**, volume and play/pause.
- **Pointer speed:** Slow, Normal, Fast or Very fast (the sliders button).

> Windows doesn't let any app type into the lock screen, or into apps running as administrator. Use **Unlock laptop** for the lock screen.

## Find my laptop

- **Map:** where the laptop is, how accurate that is, and when it was seen, plus its battery, Wi-Fi and internet address. **Directions** opens Apple Maps. Needs Location turned on in Windows.
- **Make it ring:** plays a loud sound at full volume, even if the laptop is muted, until you press **Stop the sound**.
- **Lost mode:** locks the laptop and shows your message (for example *Please call 0803 000 0000*) on its screen and on the sign-in tile. Turn it off from the same screen.

## The Alerts tab

- **On the laptop:** recent notifications from the laptop.
- **Sent to me:** everything the laptop has sent you: clipboard, links, alerts.

## The Files tab

- **Send to laptop:** pick **Photos and videos** or any file. They land in `Downloads\Cat Bridge` on the laptop and on the island's Shelf.
- **On the laptop's shelf:** the files on the Shelf. Tap one to download it to your iPhone.

## Share sheet

In Safari, Photos, Files or almost any app, tap **Share → Send to Laptop**:
- **Links** open in the laptop's browser.
- **Text** goes to the laptop's clipboard.
- **Photos, videos and files** land in `Downloads\Cat Bridge` and on the Shelf.

If it asks for the pairing link, open the Cat Bridge app once (it shares the pairing with the extension), or press **Copy pairing link** in Cat Center → iPhone and paste it.

## Shortcuts actions

Cat Bridge adds these actions to the **Shortcuts** app. They run in the background and never ask for addresses or keys.

| Action | What it does | Good for |
|---|---|---|
| **Send to Laptop** | Shows a notification (app, title, body) on the laptop | A *Notification* automation for WhatsApp, Shopify, Mail… |
| **Update Laptop** | Sends your battery level, charging state and Focus | *Battery Level*, *Charger* and *Focus* automations |
| **Copy to Laptop Clipboard** | Puts text on the laptop's clipboard | A shortcut on your Home Screen or Back Tap |
| **Open on Laptop** | Opens a link in the laptop's browser | |
| **Send File to Laptop** | Sends a file or photo | |
| **Find My Laptop** | Makes the laptop ring | Ask Siri *"Find my laptop"* |
| **Lock Laptop** | Locks the laptop | Lock it when you leave home (*Leave* automation) |
| **Start Laptop Focus Timer** | Starts a focus timer for the minutes you choose | |

Examples are in [SETUP steps 8 and 9](SETUP.md#8-your-iphones-notifications-on-the-laptop-optional).

## Settings tab

- **Laptop:** which laptop you're paired with, its address, **Scan a new code**, and unpair.
- **Unlock laptop with Face ID:** set up or remove this phone.
- **Bark guide:** how to get laptop alerts on your iPhone.
- **Shortcuts guides:** step-by-step for the automations above.
- **About:** version and links.
