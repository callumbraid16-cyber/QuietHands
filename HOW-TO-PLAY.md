# Quiet Hands

A VR horror game for 1 to 8 apes. One monster cannot see you, but it hears you. The other cannot hear you, but it sees you move.

## Put it on your Quest

1. In the Meta Horizon phone app, turn on **Developer Mode** for your headset. Meta asks you to register as a developer first.
2. Connect the headset to your PC with a USB cable. Put it on and choose **Allow** when it asks about USB debugging.
3. Open **SideQuest**, choose **Install APK file from folder**, and pick `QuietHands.apk` (from the Releases page, or the `Builds` folder if you built it).
4. On the headset, open your apps, filter by **Unknown sources**, and start **Quiet Hands**.
5. Allow the microphone if you want voice chat. The game also works without it.

Clear some space around you first. You will swing your arms a lot.

## Controls

| Do this | To |
|---|---|
| Push your hands against floors and walls | Run, jump and climb |
| Hold grip | Pick up and carry a fuse, the keycard or a bottle |
| Let go of grip | Drop or throw it (the monster may hear) |
| Throw a bottle | It smashes loudly and draws the monster to that spot, even during a chase |
| Pull the trigger, or lift your finger off it | Bend or straighten your first finger |
| Squeeze grip | Close your other three fingers |
| Rest your thumb on the stick or buttons, or lift it | Fold your thumb in, or stick it out |
| Press A (right controller) | Turn your head torch on or off |
| Hold both grips for a second, once caught | Respawn |
| Pull a trigger, once caught | Watch someone else |
| Touch a button with your hand | Use the menu |
| Poke the keys on the lobby computer | Type a room code, join, or host a room |

## A round

1. Press the red **PRESS TO BEGIN** button on the lobby wall.
2. Find 3 fuses and bring them to the fuse box in the generator room. One is always on a deep floor, down the lift.
3. Pull the lever. The power comes back, and the monster gets faster.
4. Find the keycard and hold it to the reader by the blast door.
5. Go down the ramp and stand on the yellow lift platform together to escape.

### If you are caught

You watch the others, and the text in front of you says who. After 6 seconds you can **hold both grips to respawn** in the lobby. Everyone gets 2 respawns each round. If the whole team is caught, the round waits 25 seconds for someone to come back before it is lost.

### Staying alive

Gentle touches are quiet. Hard slaps, dropped items and loud voices are not.
If the lights flicker, you hear a breath and everything goes silent, it has heard you.
Lamps also fail when it is close, and it growls now and then as it wanders, so listen for where it is.
The halls have swinging doors. Ease through them quietly, because crashing through at speed is loud. The monster can push them open too, but shut doors block its view and muffle sound.
The halls lead into big open spaces such as the atrium, the cargo bay, the reactor and the canteen. Use pillars, containers and corners to break away from it. It can follow you up the ramp onto the atrium walkway.
It cannot enter the lobby or the vents. You can also back into an open locker, but do not stay long: when it loses you it may walk up and look inside the lockers nearby.
When its breathing stops, it is listening, and it hears much further than usual. Do not move until the breathing comes back.
It remembers where it has heard you, and every fuse you fit makes it a little faster.

## The lifts and the deep floors

There are three lifts: in the middle of the main hall, in the atrium, and in the hall of the east wing. They all go to the same floors, so you can go down one and come back up another. Touch the green button outside to call a lift, step in, and touch a floor on the panel:

1. **Main floor**
2. **Wards**: sick rooms, a specimen hall and a cold store
3. **The Nest**: old labs, a hatchery and a flooded cavern

A lift takes everyone inside, and anything lying on its floor. Standing in the doorway keeps the doors open. The first monster never comes down here.

**The second monster lives on these floors.** It is completely deaf, so slap the walls all you like, but its fourteen eyes catch movement. When it clicks and stares, stand perfectly still, hands too, until it looks away. If you move while it stares, it charges. Break its line of sight and hide. It often crawls along the ceiling, so look up. It can only grab you once it has dropped.

## Monster mode: one player is the monster

The buttons are on the far wall of the big lobby hall, under **BE THE MONSTER**.

1. Touch the yellow button to pick a map: **Freight Yard**, **Ward 9** or **Snowbound Village**.
2. Touch the green button to pick the monster. **The Listener** sees every noise as a red glow, even through walls. **The Crawler** sees everything that moves nearby.
3. Whoever touches the red button becomes that monster. Everyone else has 12 seconds to hide.
4. The monster has 3 minutes to grab every ape by the head or shoulders. For the last 45 seconds it is enraged, and faster.
5. If anyone is still free when time runs out, the apes win.

**As the monster:** pull the right trigger to **lunge** forward (every 5 seconds). Pull the left trigger to **screech**, which shows every ape nearby for 2 seconds (every 18 seconds). Your hand buzzes when each is ready again.

**As an ape:** your heartbeat speeds up when the monster is close. Each player can respawn once.

Computer apes fill in when there are fewer than 4 apes to hunt, so it works solo too.

## Hat shop

The shop is through the wide opening on the right-hand side of the lobby hall. It has 12 hats, from 30 to 400 tokens. Touch the sign under a hat to buy it, and touch it again to take it off or put it back on. Other players see your hat.

The **fitting room** is behind the red curtain at the far end of the shop. Touch any hat in the closet to try it on for free, and look in the mirror. Touch it again to take it off. It goes back when you leave the room.

You start with 50 tokens and earn more by playing: 5 for each fuse fitted, 60 for escaping (25 if you were caught but your team got out), 10 for each ape you catch as the monster plus 20 for catching them all, and 40 for surviving a hunt (10 if you were caught). Tokens are only for this game and are saved on your headset. There is no real money.

## Play with friends

Everyone needs the same version of the game and an internet connection. Use the computer beside the lobby door:

1. One player presses **HOST ROOM**. The screen shows a 6-character code to tell the others.
2. Everyone else types the code and presses **JOIN**. **DEL** removes one character and **CLEAR** removes them all.
3. **PLAY SOLO** leaves the room.

Point your finger to press keys with the tip. Lift your hand off the keys between presses. The wall menu can also create and join rooms.

If you build the game yourself from the project files, first link your own free Unity project in **Edit > Project Settings > Services** and turn on **Relay** for it.

## Good to know

- You are an orange gorilla with a head lamp. Friends who join get other fur colours, and a hat takes the place of the lamp.
- After each round, the lobby shows how long you lasted. Your best escape time is saved on your headset.
- If you join while a round is running, you watch first, and can hold both grips to join in.
- If the headset cannot keep up, the game slowly lowers sharpness and torch shadows to stay smooth.

- The arm movement is adapted from [GorillaLocomotion](https://github.com/Another-Axiom/GorillaLocomotion) by Another Axiom, used under the MIT License.
- **Report** mutes the player and saves a note on your own headset. It is not sent to anyone, because there is no moderation service behind this game.
- If you feel sick, raise **Comfort vignette** in Settings and take a break.
- **Reduced flashing** softens the flickering lights and the jumpscare. It does not make the game safe for people with photosensitive epilepsy.
