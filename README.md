# XarxesSocketAndEveryoneElse

Our project for Xarxes i Jocs Online:

- Labs 6 and 7 (Deliverable 4): world state replication in Leaf Leap. It is the first section, and it is also the report.
- Lab 4 (Deliverable 3): Leaf Leap, a small climbing race for 2 or more players over UDP. It starts from the lobby.
- Lab 2 (Deliverable 2): a lobby with a waiting room and a chat. It worked over TCP and over UDP. Since Deliverable 4 the chat goes over TCP and the rest over UDP.
- Lab 3: binary serialization of the player data and of every message.

## Deliverable 4: world state replication

Leaf Leap is now a replicated world. The host has the real world, and a replication manager copies it to the other PCs over UDP.

Every player is a capsule at the bottom of its own beanstalk, and all the beanstalks are the same. Each leaf is on the left or on the right of the stalk. Pressing the side of the next leaf climbs to it, and pressing the wrong side makes you fall. What is new is the seeds: they appear on the leaves above the players, and whoever lands on one fills part of the super jump bar. After 30 seconds, the highest player wins.

### How to run it

1. Run `My project.exe` once for each player (up to 6). You can also open the project in Unity 6000.3.29f1, open `Assets/Scenes/MainMenu` and press Play.
2. One player hosts: write a name and a port (9050 by default) and press Host.
3. The others write a name, the IP of the host and the same port, and press Join.
   - On the same PC, leave `127.0.0.1`.
   - On another PC in the same network, use the IP shown in "Your IP" on the host. The host has to allow the game through the Windows Firewall, for both TCP and UDP.
4. When everybody is in the waiting room, the host presses Start. A player can also join while a round is being played.
5. Controls:
   - A or Left arrow: jump to the leaf on the left.
   - D or Right arrow: jump to the leaf on the right.
   - Space: super jump (3 leaves), when the bar at the bottom is full. Each right jump in a row fills 1 of its 10 steps, and each seed fills 3. A wrong jump takes away the steps of the jumps, but not the ones of the seeds, and a bar that is already full stays full.
   - Leave, at the top left: back to the menu.
   - F1, during the game: network overlay, with the ping, the packets, the network ID of every object and three sliders to add latency, jitter and loss. The sliders only affect what that window sends. The overlay covers Leave, so it has a Disconnect button that does the same.
6. When the round ends, everybody sees the results, and the host can press Play again.

### Replication model

We use passive replication. The host runs the server, and only the server has the real world: it creates the objects, updates them and destroys them. 20 times a second it sends the state of all of them to every player. The other PCs copy what they receive, and they do not simulate the other players or the seeds.

Why passive:

- A wrong or lost state is corrected by the next packet, 50 ms later. With active replication, one lost input would leave two players in different worlds for the rest of the round.
- The seeds appear in random places, and the jumps depend on the time of each frame. With active replication every PC would have to get exactly the same numbers. With passive replication only the server decides.
- A player who joins in the middle of a round only needs the next packet. It does not need everything that happened before.
- The disadvantage is that the packet grows with the number of objects, but here there are few. With 6 players and 6 seeds it takes about 420 bytes at most, so each client receives about 8 KB per second.

What each player sends:

- Each client moves its own capsule and sends its state (`ClimberState`) 20 times a second, like in Deliverable 3. We keep sending state because the game is about pressing fast, and this way your capsule jumps the moment you press the key.
- The server only accepts the state of the capsule that belongs to that client, and only if it is newer than the last one. It puts it in its world, and the replication packet takes it to everybody.
- A client does not apply the server's copy of the position of its own capsule, because it arrives one round trip late and the capsule would jump backwards. It does apply the number of seeds, because that is decided by the server.

### What we replicate

| Object | Data | Bytes in the packet |
|---|---|---|
| Capsule (type 0, `NetClimber`) | position, rotation, column (its beanstalk and its colour), level, action (idle, jump, fall or super jump), seeds taken and name of the player | 30, plus the name |
| Seed (type 1, `NetSeed`) | position and rotation | 22 |

Both sizes include the network ID, the action and the type of the object.

What can be calculated on each PC is not replicated: the beanstalks (every PC builds them from the seed number in `GameStart`), the timer, the camera, the texts on the screen, how the capsule stretches in each action, and how the seeds spin.

### Replication manager

There are two classes, in `Assets/Lab7/Scripts`: `ReplicationManagerServer` on the host and `ReplicationManagerClient` on the other PCs. Both use a `LinkingContext` (`Assets/Lab6/Scripts`), the table that says which GameObject has each network ID. Only the server creates IDs.

The packet:

```
[Replication][sequence][count]         9 bytes
  [id][Create ][type][fields...]
  [id][Update ][type][fields...]
  [id][Destroy]                        5 bytes
```

On the server:

- The game marks what happens to each object with `MarkCreate`, `MarkUpdate` or `MarkDestroy`. If an object has several marks in the same tick, only one is sent, and Create and Destroy win over Update.
- 20 times a second, `WorldServer` applies the last state of each player, marks every object with Update, and sends what `WritePackets` returns to every client. We send the full world every tick, because it is small and a lost packet is replaced by the next one.
- The manager does not know what a capsule or a seed is. Every object inherits from `NetObject` and writes and reads its own fields with `Write` and `Read`.

On the client, for each entry of the packet:

- Create and Update are read the same way. The client looks for the ID, creates the object from its prefab if it does not have it, and lets the object read its fields. The prefabs are in the list `netPrefabs` of the LeafLeap scene, the same for both sides: 0 is Climber and 1 is Seed.
- Destroy removes the object and its ID.

When the network fails:

| What happens | What we do |
|---|---|
| An Update is lost | The next one replaces it, 50 ms later |
| A Create is lost | The server repeats it for 1 second. An Update has the type too, so it also creates the object |
| A Destroy is lost | The server repeats it for 1 second, so no object stays on the screen forever |
| An old packet arrives late | Every packet has a sequence number. The client ignores the ones older than the last it read |
| The packet is too big | Over 1200 bytes it is split into several packets, each one with its own header |
| A player joins late | The server marks every object with Create. The players who already have them just update them |
| A packet is broken | It is ignored, and the game continues |

The IDs and the sequence numbers are not reused when the host presses Play again, so a late packet of one round cannot touch the objects of the next one.

### Objects created and destroyed while playing

- Seeds. Every 2.5 seconds the server puts a seed 3 to 6 leaves above a random player, with one seed at most on each beanstalk. It is destroyed when its player lands on it, after 8 seconds, when that player leaves, or when the round ends. Only the server decides who takes a seed, and the number of seeds is replicated with the capsule.
- Capsules. They are created when a player enters the round, and destroyed on every screen when the player leaves or times out.

### UDP and TCP

TCP only carries the chat. Everything else goes over UDP: joining, the list of players, the pings and the game. There is one room, and both protocols use the same port number, so there is nothing to choose in the menu.

The virtual connection over UDP:

- The client sends a `Hello` with its version of the game and its data, once a second until the answer arrives. The server answers with a `Welcome` (player ID and name), or with a `Refuse` and the reason: another version, the room is full, or the name is taken.
- For each player the server keeps a `ClientProxy`: address, player ID, capsule, last state, ping and when it was last heard.
- The client sends a `Ping` 4 times a second, and the server answers with a `Pong`. The waiting room and the F1 overlay show the ping.
- 5 seconds of silence close the connection on both sides. The server removes the player and destroys its capsule, and the client goes back to the menu with a message. If your own window freezes, that time does not count as silence of the others.

### Messages

| Byte | Type | Content | Who sends it |
|---|---|---|---|
| 1 | Text | a string: `PLAYERS:` and `LEAVE:` over UDP, `JOIN:` and `CHAT:` over TCP | both |
| 2 | Player | the name, level and team of a player | server |
| 3 | ClimberState | sequence, id, x, y, z, rotation, level, action, and if it is the last one of the round (31 bytes) | client, 20 times a second |
| 4 | GameStart | seed of the beanstalks, time left, and the ID of your capsule (0 if you only watch) | server, every 0.2 s until the client answers Ready |
| 5 | GameOver | the seed, and the name and metres of each player, highest first | server, every second until the next round |
| 6 | Replication | the packet of the replication manager | server, 20 times a second |
| 7 | Hello | version, and the data of the player | client |
| 8 | Welcome | player ID and name | server |
| 9 | Refuse | the reason | server |
| 10 | Ping | the time of the client, and its last ping | client, 4 times a second |
| 11 | Pong | the same Ping, back | server |
| 12 | Ready | the seed of the round the client is in | client |

### Where the code is

In `My project/My project/Assets`:

- `Lab2/Scripts`: the menu and the waiting room (`LobbyUI`), the UDP server and client, the TCP chat, `ClientProxy`, and `UdpSender`, which every UDP packet goes through.
- `Lab3/Scripts`: the messages and how they are serialized.
- `Lab4/Scripts`: the game. `LeafLeapGame` is the round, the keys and the HUD. `WorldServer` is the world of the host and `WorldClient` is the copy on the other PCs. `NetClimber` and `NetSeed` are the replicated objects, `SeedSpawner` decides about the seeds, `Beanstalks` builds the scenery and `GameDebug` fills the F1 overlay.
- `Lab6` and `Lab7`: the linking context, the network simulator and the replication managers, with the test scenes of the handouts. The files that end in `Solution`, the tests, `NetObject`, `NetPlayer` and `NetDebugOverlay` were given by the teacher, and the linking context, the simulator and the managers started from the handouts.

### What improved since Deliverable 3

The feedback we got was to have the chat over TCP and the game over UDP. Now it works that way, in a single room.

What was wrong in Deliverable 3, and is fixed:

- If the host closed the game, the others could stay in it without results. Now they go back to the menu after 5 seconds of silence at most.
- A player who joined during a round had to wait until the host pressed Play again. Now it enters the round and sees what the others see. With less than 5 seconds left it only watches, and plays the next one.
- A player who left was only hidden after 3 seconds. Now its capsule is destroyed on every screen.
- The camera did not move sideways, and some beanstalks could be outside the screen. Now it moves back until all of them fit, and the room has a maximum of 6 players, each one with its own colour.
- With lag, the last jump of a player could arrive after the results. Now the host waits until every player has sent its last state, 2 seconds at most.
- `GameStart` was sent only 3 times. Now it is repeated until the client answers.
- An old position could arrive after a newer one and move a capsule back. Now the states and the replication packets have a sequence number.
- Two players could have the same name, and a build of another version could not join but nothing said why. Now the server refuses them and the menu shows the reason.

What is new: the seeds, the ranking during the round, the ping in the waiting room, the shapes of each action, and the F1 overlay with the network simulator.

### How we tested it

We played with 3 players on one PC, with the sliders of the overlay at the same values in every window. "200 ms" is in each direction, so the ping is twice that.

| | No lag | 200 ms of latency | 10 % of loss |
|---|---|---|---|
| Ping | 0 to 10 ms | about 400 ms | 0 to 10 ms |
| Your own capsule | jumps at once | jumps at once | jumps at once |
| The other capsules | perfect | late | on time, with small jerks |
| Seeds | disappear on every screen | disappear on every screen | disappear on every screen |
| Results | the same on every screen | the same on every screen | the same on every screen |

With 200 ms and with 10 % of loss we also checked that:

- A player can join in the middle of a round.
- Play again works for everybody.
- If we end a client from the Task Manager, its capsule disappears from the other screens.
- If we end the host from the Task Manager, the others go back to the menu. On one PC this is immediate, because Windows tells them that the port is closed. Between two PCs that notice may not arrive, and then they go back after the 5 seconds of silence.

So what breaks with lag is only what you see of the others: with latency it is late, and with loss it has small jerks. The world is still the same on every screen. We found no other problems in these tests.

We have not tested this version between two PCs.

The test scenes of the handouts, `S_LinkingTest` (Lab 6) and `S_ReplicationTest` (Lab 7), pass all their tests.

### Known bugs

1. If a game crashes or is ended from the Task Manager, nobody can join with that name until the server notices, up to 5 seconds later. Until then it answers that the name is already taken.
2. With 6 players, the ranking at the right of the screen covers a bit of the last beanstalk.

### Limits

These are consequences of how the game is designed:

- The server trusts the state that each player sends, so a modified client could send a false height. It is the price of sending state.
- With latency you see the others late, because each capsule only glides towards the last state that arrived.
- If the last state of a player takes more than 2 seconds to arrive, its last jump does not count in the results.
- If the host leaves, the game ends for everybody. No other PC takes its place.
- If the window of a player freezes for more than 5 seconds, that player is disconnected. If it is the window of the host, the others are.
- The chat is only in the waiting room, and it shows the latest lines. You cannot scroll back to the older ones.
- Every player needs a build of the same version.

### What each member did

- Mario: the chat over TCP and everything else over UDP in a single room, the linking context and the network simulator (Lab 6), the replication managers (Lab 7), and this report.
- Didac: the network IDs and the linking context in the game, the F1 overlay with all the UDP packets going through the simulator, and the replication managers in the game: the world of the host and its copy on the clients, the replicated capsule, and the ranking.
- Ton: the virtual connection (Hello, Welcome, Refuse, pings and timeouts on both sides), the seeds, joining in the middle of a round, splitting the big packets, waiting for the last states before the results, and the rest of the fixes.

## Project Deliverable: Leaf Leap

This section describes Deliverable 3. Deliverable 4 replaced the `Transform` message with the replication packets, and changed `GameStart` and `GameOver`.

Every player is a capsule at the bottom of its own beanstalk, and all the beanstalks are the same. Each leaf is on the left or on the right of the stalk. Pressing the side of the next leaf climbs to it, and pressing the wrong side makes you fall. After 30 seconds, the highest player wins.

### How to run it

1. Run the game's .exe once for each player. You can also open the project in Unity 6000.3.29f1, open `Assets/Scenes/MainMenu` and press Play.
2. One player hosts and the others join, the same way as in the lobby (see Lab 2 below). On another PC use the IP shown in "Your IP", and allow the game through the Windows Firewall.
3. When everybody is in the waiting room, the host presses Start, and every player moves to the game.
4. Controls:
   - A or Left arrow: jump to the leaf on the left.
   - D or Right arrow: jump to the leaf on the right.
   - Space: super jump, when the bar at the bottom is full.
   - Leave, at the top left: back to the menu.
5. When the round ends, everybody sees the results. The host can press Play again to start another round with a new beanstalk.

### Main scene

`Assets/Scenes/MainMenu` is the scene to start from, and the first one in the build. The game is `Assets/Lab4/Scenes/LeafLeap`, which the lobby loads when the host presses Start. If you open LeafLeap directly, it sends you back to the menu, because there is no connection yet.

The game code is in `My project/My project/Assets/Lab4/Scripts`: `LeafLeapGame` for the game and `GameDTO` for the data of the new messages. The network code is still in `Lab2/Scripts`, and the messages in `Lab3/Scripts`.

### State or input

We send the state. 20 times a second, each player sends where its capsule is and which way it faces, in a `Transform` message.

Why:

- The game is about pressing fast. With the state, your own capsule jumps the moment you press the key, without waiting for the server.
- A lost state does not matter, because the next one arrives 50 ms later and replaces it. With input, a lost "jump left" would leave the server with the capsule on a different leaf than the one the player sees.
- The other PCs only have to move each capsule towards its last position, so the climbing code only runs on the PC of its owner.

How it travels:

- Each client sends its `Transform` to the server. The server keeps the last one of each player and sends it to all the others.
- The server only accepts the state of the capsule that belongs to that client, so nobody can move someone else's capsule.
- The host plays too. Its game has a client connected to its own server, so the host's capsule is the object the server controls, and it reaches the others the same way.
- The downside of sending the state is that a modified client could send any height. For this game we accept it.

### Messages

Same rules as in Lab 3: a type byte first, and then the data written with `BinaryWriter`. Lab 4 adds three types:

| Byte | Type | Content | Who sends it |
|---|---|---|---|
| 3 | Transform | id, x, y, z and rotation (21 bytes with the type byte) | Each client to the server, and the server to the others |
| 4 | GameStart | seed, round length, your id, how many players, and then the id and name of each one | The server to each client, when the host presses Start or Play again |
| 5 | GameOver | how many players, and then the id and metres of each one, highest first | The server to everyone, when the round ends |

- The beanstalk is not sent. Every PC builds it from the seed in GameStart, so it is the same on every screen.
- The `PING:` of the lobby keeps going during the game. The server still drops players who disappear, and the NAT row of each player stays open.

### Extras

- Jump. All the movement is jumping: every key press is a jump with an arc to the next leaf, and the capsule turns to the side it jumps to (the dark visor shows it). A jump to the wrong side makes it fall to the first leaf below on that side, or to the ground, and it cannot move for a moment. The state is sent during the whole jump, so the others see the arcs and the falls too.
- Other actions: the super jump. 10 right jumps in a row fill the bar at the bottom of the screen, and then Space jumps 3 leaves at once. A wrong jump empties the bar.
- More than 2 players, all seeing each other. Every player in the room gets a beanstalk and a colour, and sees all the other capsules move. We tested it with 3 players.
- A complete game experience, even with lag, with a win condition and a restart:
  - Each round lasts 30 seconds, with a timer at the top.
  - When the time is up, the host decides the ranking from the last state of every player (each leaf is 10 m) and sends it in a GameOver. Everybody sees the results and the winner. If several players end at the same height, they all win.
  - The host can press Play again: everyone gets a new beanstalk and a new round starts. The others see "Waiting for the host to play again".
  - With lag or lost packets:
    - GameStart is sent 3 times, 0.2 s apart, so one lost copy does not leave a player behind. The copies of a round that already started are ignored.
    - GameOver is sent again every second until the next round.
    - The host waits half a second after the end before deciding, so the last states can arrive.
    - The other capsules glide towards their last state instead of jumping from one to the next.
    - A capsule that gets no states for 3 seconds is hidden, because that player has left.
    - If the connection with the server is lost, the player goes back to the menu with a message.

### Known bugs

These were the bugs of Deliverable 3. What changed in each one is in "What improved since Deliverable 3".

- If the host closes the game, the others only notice it if their PC gets an error back from the host's PC, and between two PCs this does not always happen. Then they stay in the game: the round ends, but the results never arrive. Leave takes them back to the menu.
- A player who joins while a round is being played waits in the waiting room until the host presses Play again.
- The camera does not move sideways. With more than 6 players, or in a window that is taller than wide, the beanstalks at the sides can be outside the screen. With more than 6 players the colours also repeat.
- With a lot of lag, the host can decide the results before the last jump of a player reaches it, so that jump may not count.
- Builds from Deliverable 2 or Lab 3 cannot join a room of this version.

### What changed since Deliverable 2

- Lab 3: every message starts with a type byte, and the data travels in binary. When joining, each player sends its level and its Pokemon team (`PlayerDTO2`), and the waiting room shows them. This works in TCP and in UDP.
- The host has a Start button in UDP rooms.
- Three new messages: Transform, GameStart and GameOver.
- The new game scene, LeafLeap.
- The client, and the server on the host, are kept when the scene changes, so the lobby and the game use the same UDP socket and the same keep-alive. Leaving the game closes them and goes back to the menu.
- The menu and the game screen fit any window size.
- We removed the Solution scripts of the Lab 2 handout, which the project did not use.

### What each member did

- Mario:
  - Lab 3: the type byte in front of every lobby message, in the four socket scripts, and the `Messages` class that adds it and reads it.
  - Lab 4: the Start button, the GameStart message, moving every player to the game scene while keeping the connection, and the LeafLeap scene with one beanstalk per player built from the seed.
- Didac:
  - Lab 3: joining with the `PlayerDTO2` (Player message) in TCP and UDP, and the server sending the data of every player to everyone.
  - Lab 4: climbing with left and right, falling after a wrong jump, the Transform message 20 times a second, the server passing each state to the others, and the smooth movement of the other capsules.
- Ton:
  - Lab 3: the `Serializer` (binary and JSON) with its test scene, and the level and team of each player in the menu and in the waiting room.
  - Lab 4: the 30-second round, the results and the winner (GameOver message), Play again, sending GameStart and GameOver more than once so they arrive, the super jump with its charge bar, the top bar that always stays on screen, and removing the unused Solution scripts.

## Lab 2: lobby and chat (Deliverable 2)

In Deliverable 2 the whole lobby could work over TCP or over UDP, and the protocol was chosen in the menu. Since Deliverable 4 there is one room, with the chat over TCP and everything else over UDP.

### How to run it

1. Run `My project.exe` once for each player. You can also open the project in Unity 6000.3.29f1, open `Assets/Scenes/MainMenu` and press Play.
2. One player hosts: write a name and a port (9050 by default) and press Host.
3. The other players join: write a name, the IP of the host and the same port, and press Join.
   - On the same PC, leave `127.0.0.1`.
   - On another PC in the same network, use the IP shown in the "Your IP" field of the host. The host may have to allow the game through the Windows Firewall.
4. In the waiting room, write in the box and press Enter or Send to chat. Press Leave to go back to the menu.

### What we built

- A menu to create a game (Host) or to join one (Join).
- A waiting room with the list of players. It updates every time somebody joins or leaves.
- A chat where every line reaches all the players in the room. It also says when a player leaves.
- All of it in TCP and in UDP (until Deliverable 4).
- In UDP, each client sends a ping every second (4 per second since Deliverable 4). If the server hears nothing from a client for 5 seconds, it removes it from the list.

The code is in `My project/My project/Assets/Lab2/Scripts`: the TCP and UDP servers and clients, and `LobbyUI` for the menu and the waiting room.

### Bonus parts

- The host also plays: it appears in the list and can chat.

### Known problems

- We thought the UDP timeout was not working. The assignment says that when a client closes its window or crashes, no LEAVE arrives, so the server needs a timeout. But when we closed a client window, the chat showed "Player left" right away instead of waiting 5 seconds. In the end the timeout does work: closing the window normally still sends LEAVE. If you end the client from Task Manager > Details > End Task, it cannot send anything, and after about 5 seconds the chat shows "Player X timed out".
- In UDP, if the host disappears, players on other PCs may stay in the waiting room, because nothing tells them that the server is gone. In TCP they are sent back to the menu. (Fixed in Deliverable 4.)
- Two players can join with the same name. (Fixed in Deliverable 4.)
- The chat only shows the latest lines. You cannot scroll back to the older ones.

## Lab 3: data serialization

### What we added

- `Serializer` turns a `PlayerDTO` and a `PlayerDTO2` (name, level and a list of Pokemon) into bytes with `BinaryWriter`, and back with `BinaryReader`. It also does the same with JSON to compare: the test player is 90 bytes in JSON and 31 in binary.
- To check it, open `Assets/Lab3/Scenes/S_SerializationTest` and press Play. Every test says PASS.
- In the lobby menu, each player sets a level and a list of Pokemon. The waiting room shows the level and the team of every player.

### Message format

These are the messages of Lab 3. The current list is in the section of Deliverable 4.

Every message starts with one byte that says what it is:

| Byte | Type | Content |
|---|---|---|
| 1 | Text | A string written with `BinaryWriter`: `CHAT:hello`, `PLAYERS:Anna,Marc`, `LEAVE:` or `PING:` |
| 2 | Player | A `PlayerDTO2`: the name, the level, how many Pokemon, and then the name of each one |

- To join, a client sends its `PlayerDTO2`. If it sends it again later, the server updates its data.
- Every time a player joins, leaves or changes its data, the server sends the `PlayerDTO2` of every player to everyone, and then the `PLAYERS:` list.
- In TCP every message also has its length in front, in 4 bytes. In UDP one datagram is one message.
- Byte order: both ends use `BinaryWriter` and `BinaryReader`, which are always little-endian, so nothing has to be converted.

### Known problems

- Builds from Lab 2 and builds from Lab 3 cannot play together, because the messages are different. Everyone needs a build of the same version.
- If two players use the same name, both show the same level and team in the list. (Fixed in Deliverable 4: the second one cannot join.)