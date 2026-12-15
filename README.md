# XarxesSocketAndEveryoneElse: Leaf Leap

Leaf Leap is a climbing race for 2 to 6 players over UDP, made for Xarxes i Jocs Online by Mario Martos, Didac Sillue and Ton Casals.

This README explains how to run it and how to play. The report of Deliverable 5 (latency and jitter) is in [REPORT.md](REPORT.md).

## The game

Every player is a capsule at the bottom of its own beanstalk, and all the beanstalks are the same. Each leaf is on the left or on the right of the stalk. Jump to the side of the next leaf to climb to it. If you jump to the wrong side you fall to the first leaf below on that side, and you cannot move for a moment.

Seeds appear on the leaves above the players. Landing on one gives you a seed:

- It fills 3 steps of the super jump bar.
- You can throw it at a rival once. A hit makes the rival fall 2 leaves.

Each leaf is 10 m. After 30 seconds, the highest player wins.

## How to run it

1. Run the game's .exe once for each player. You can also open the folder `My project/My project` with Unity 6000.3.29f1, open `Assets/Scenes/MainMenu` and press Play.
2. One player hosts. Write your name, choose the colour of your capsule, leave the port at 9050 (or write another one) and press Host game.
3. The others write their name, choose a colour, write the Server IP and the same port, and press Join game.
   - On the same PC, the Server IP is `127.0.0.1`.
   - On another PC of the same network, use the IP that the host sees under "Your IP, for the other players". The host has to allow the game in the Windows Firewall. The game only uses UDP, on that port.
4. In the waiting room you see the players and you can chat. When everybody is in, the host presses Start game.
5. If somebody already has the colour you chose, you get the next free one.
6. A player can also join while a round is being played. With less than 5 seconds left, it watches and plays the next round.

The server can refuse a player, and the menu says why: the room is full (6 players), the name is already taken, or the build is another version. Everybody needs a build of the same version.

## Controls

| Key | What it does |
|---|---|
| A or Left arrow | Jump to the leaf on the left |
| D or Right arrow | Jump to the leaf on the right |
| Space | Super jump, 3 leaves up, when the bar at the bottom is full |
| Left click on a rival | Throw a seed at it. The panel above the bar says how many you can throw |
| Enter | Open the chat, and Enter again to send. Esc closes it without sending |
| F1 | Show or hide the network overlay |
| Leave (top left) | Go back to the menu |

The super jump bar has 10 steps. Each right jump in a row fills 1, and each seed fills 3. A wrong jump or a hit takes away the steps of the jumps, but not the ones of the seeds. A full bar stays full until you use it, and your capsule shines so the others know.

While you write in the chat your capsule does not move.

## A round

1. A 3, 2, 1 countdown. Nobody can move yet.
2. 30 seconds of climbing. The timer is at the top right and the ranking under it.
3. The results, the same for everybody. The host can press Play again for a new round with a new beanstalk. The others wait for it.

## Testing with lag

The game has a network simulator, and every packet goes through it.

1. During a round, press F1 in every window.
2. Move the sliders: Latency (s), Jitter (s) and Loss (0 to 1). They change what that window sends, so put the same values in every window. The values of the statement are 0.100, 0.030 and 0.100.
3. The values stay for the next rounds, and go back to 0 when you leave to the menu.

The overlay also shows the packets per second, the ping, the RTT and the loss of every connection, and the network ID of every object. On a client it also shows how many of your inputs the server has not answered yet, and how many times your capsule was corrected. The overlay covers the Leave button, so it has a Disconnect button that does the same. With the overlay open you can still play, but clicks on the overlay do not throw seeds.

The loss in the overlay is about twice the slider, because a packet whose ack is lost also counts as lost. The report explains this and the other numbers.

## Main scene and code

`Assets/Scenes/MainMenu` is the main scene and the first one in the build. The game is `Assets/Scenes/LeafLeap`, which the menu loads when the host presses Start game. If you open LeafLeap directly, it sends you back to the menu, because there is no connection yet.

The scripts are in `My project/My project/Assets/Scripts`:

- `Network`: the UDP server and client, the connection with sequence numbers and acks, the reliable channel, the replication managers, the messages and the simulator.
- `Lobby`: the menu, the waiting room and the colour picker.
- `Game`: the round (`LeafLeapGame`), the world of the host and its copy on the clients, the capsules with prediction and interpolation, the seeds, the shots, the camera, the HUD and the chat.
- `Debug`: the F1 overlay.

The instructions and reports of the older deliverables are in the history of this repository.
