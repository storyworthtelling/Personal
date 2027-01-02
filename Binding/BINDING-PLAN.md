# Binding, the home app

Binding replaces Google Home on the phone: a hand-drawn map of the house where a tap switches a light, and routines that run by
themselves. It is the suite's home app, for both adults equally. The worth of it, in the owner's words: "I hardly open it".

The rulings below come from the owner's answers and eleven rounds of mock-ups (January 2027). The mock-ups are the
specification, drawn with invented people and an invented house. **The household's real rooms, things, addresses, names and
keys never go in the repository.**

## Approved screens

| Screen | What it settles |
|---|---|
| 1. The house | Tabs: House, Routines, Settings. Every floor from above on one long page of graph paper. The house is colored pencil; every smart thing is drawn in pen at its true size. Light pools where a lamp is on, dusk hatching after sunset. A pin marks the likely room and nothing moves |
| 2. A room | The map closer, with a rectangular post-it per thing, colored by type: lights yellow, sound and screens blue, appliances apricot, heating pink, safety green, the door lilac. A tap switches; a hold dims and colors |
| 3. Finding and adding | Find my things, scan a code, will it work. A new thing waits behind the dog-ear, never in a pop-up |
| Placing | A thing's card burns away to its drawing, which shrinks onto the map (about 2 seconds, a deliberate exception to the three motion durations; simply there with animations off). It can be moved, turned, or pulled off the map, when its card grows back. A thing off the map still works |
| 4. Settings | Exactly as the other apps' Settings. Things are listed worst first. Diagnostics is the shared page, collected by the weekly log loop |
| 5. Routines | An index card each, on graph paper. Made by saying it, read back on the map, rehearsed in the real house. Conditions are if, and, or, not and brackets, each line showing whether it is true now; steps branch with if, or if and otherwise |
| 6. The morning | Light and music rise together. One morning can be later or skipped. Any routine can be paused until a day |
| 7. Heating | A range for each part of the day. Nest is put back when it leaves the range, and the owner is asked once when it keeps doing so |
| 8. The front door | Who is there, who is home, and an offer to say you are running late |
| 9. Alerts | Smoke, "Just cooking?", the oven left on, laundry, the dog's evening |
| 11. Drawing the house | Corners marked through the camera, or a room drawn by hand |

Screen 10, the Nest Hub pages, is **parked and not approved**; it comes back with the other Hub work. The watch comes last.

**Paper:** the House and Routines are on graph paper. Settings and its pages are plain paper.

## Rules that outlive a screen

- **Speed:** a light is on within a second by day, over about 3 seconds in the evening and 10 in the night, and its glow starts at once. Off fades the same way. A thing that can't fade is immediate.
- **A light comes on right for the hour.** Brightness and color by hand are for fun, and hold until the light is turned off.
- **When two routines want the same thing, the later wins,** and a hand beats both.
- **When a thing fails,** keep trying, then tell, with the likely cause, and remember it. A routine's missed step is always a notice. Mend first, then suggest replacing it.
- **Notices go to whoever is home.** Speakers are quiet after the children's bedtime, where someone is asleep, and during calls.
- **Smoke beats every quiet hour** and never says which way is safe. The app never calls 911 by itself. It adds to the alarms and never stands in for them.
- **Faces are matched on the phone only.** A stranger's picture is let go after a day.
- **The dog's light and music follow the dog,** never the whole house.
- **Score only casts.** Every routine and trigger belongs here.
- **Logs carry the kind of thing and how it is reached,** never a name, a room, an address or who was home.
- **Phone first, then the home server,** so everything that finds or runs a thing is plain .NET with no Android in it.

## Order

1. `Storyworthtelling.Things`: finding things and switching them over the Wi-Fi (WiZ; Tuya, which is Smart Life and many others). **Done.**
2. The app, with Settings, Things and mending: **done**, with WiZ, Smart Life and Google's speakers, Hubs and TVs. Next the replacement page and its shopping list, then the other roads: Hue over Bluetooth, and the accounts (Eufy, LG, Nest, Ring).
3. The map and rooms.
4. Routines and the morning.
5. Heating, the door, appliances, alerts.
6. The watch. The Hub pages with the other Hub work.

## What is known of each road

- **WiZ:** local, no account. The newest lights take changes only when signed with a key the WiZ app exports.
- **Tuya:** local with a key for each device, which Tuya's cloud hands over once, through the household's own developer project (iot.tuya.com, with the Smart Life app linked to it). Its free trial ends and the keys don't. Versions 3.3, 3.4 and 3.5.
- **Google's speakers, Hubs and TVs:** local, no account. They say how they are and take sound and volume; Score's casting already talks to them.
- **Nest:** Google's device access ($5, once). The thermostat's own schedule can't be read, so the schedule lives here.
- **Ring, Nest Protect:** no official way in. The app says so, and offers Ring's or Google's own app when it stops working.
- **Matter:** a phone makes a poor controller, so this may wait for the server.

Nothing here has met a real device.
