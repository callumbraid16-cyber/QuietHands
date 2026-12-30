# Quiet Hands

A VR horror game for Meta Quest, for 1 to 8 apes. You run, jump and climb by pushing off the floors and walls with your hands, in an abandoned underground base that is not empty.

![The gorilla players, in all 8 colours](docs/gorillas.png)

- **Two monsters.** One is almost blind, hunts by sound and looks inside lockers. The other is deaf, hunts by movement and crawls along the ceiling.
- **A full round.** Find 3 fuses, restart the generator, find the keycard and escape together.
- **Respawns.** If you are caught, watch your friends, then come back.
- **Be the Monster.** One player hunts the others on 3 separate maps, as either monster, with a lunge and a screech.
- **Moving fingers.** Point, grab and wave with your controllers, and friends see it.
- **Hat shop.** 12 hats, a fitting room and a mirror. Tokens are earned by playing, and there is no real money.

## Download and play

1. Get `QuietHands.apk` from the **Releases** page of this project.
2. Turn on Developer Mode for your headset in the Meta Horizon phone app.
3. Install the file with SideQuest, then find the game under **Unknown sources** on the headset.

[HOW-TO-PLAY.md](HOW-TO-PLAY.md) has the full steps, the controls and tips.

## Good to know

- This is an early test version. Its automatic tests pass, but it has not been checked on a real headset yet.
- Solo play and private online rooms are in the download. Online rooms have only been tested with two copies on one PC. If you build the game yourself, link your own Unity project with Relay first.
- The game has flickering lights, sudden loud sounds and jumpscares.

## Thanks

The arm movement is adapted from [GorillaLocomotion](https://github.com/Another-Axiom/GorillaLocomotion) by Another Axiom, under the MIT License. The licence text is in `Assets/StreamingAssets/THIRD-PARTY-LICENCES.txt` and inside the app.

## Open the project

Use Unity 2021.3.45f1 with Android Build Support. First choose **Quiet Hands > 4. Build whole game** from the menu: it makes the map, which is too big to store here. The main scene is then `Assets/Scenes/Facility.unity`. The Blender scripts that make the models are in `Tools/models`.
