# Leaf Leap: Deliverable 5 report (latency and jitter)

Mario Martos, Didac Sillue and Ton Casals.

How to run the game is in the README. This report explains what we did against latency and jitter, how we tested it, the bugs we know about, and what changed since Deliverable 4.

## The game in a few lines

Every player climbs its own beanstalk by jumping to the leaf on the left or on the right. Jumping to the wrong side makes you fall. Seeds appear on the leaves. A seed fills part of the super jump bar, and you can also throw it at a rival with the mouse: a hit makes the rival fall 2 leaves. After 30 seconds the highest player wins. One player is the host (server and client at the same time), and up to 6 can play.

## How the network works

Everything goes over UDP now, also the chat.

- Each side sends one packet every tick (50 ms), with all the messages of that tick inside. We do it this way because with jitter two packets sent at the same moment can arrive in any order, and the older one would be thrown away.
- Every packet has a sequence number and the acks of the packets that arrived from the other side (`DeliveryNotificationManager`). So each side knows which of its packets arrived and which were lost. A packet older than the last one we read is ignored.
- Messages that must arrive go in a reliable channel (`ReliableChannel`, inside `Connection`). They are written in every packet until the ack of one of those packets comes back, and the receiver reads each one once and in order. We use it for Welcome, the player list, the chat, GameStart, Ready, GameOver, the inputs, the shots and the shot results.
- The world state (replication) does not use the reliable channel, because a newer state replaces the old one 50 ms later. Ping and Pong do not use it either. Hello is repeated by hand every 0.25 s until the Welcome arrives, because before that there is no connection yet.
- Each client has its own replication manager on the server. A lost Update is not sent again (the next one is newer), but a lost Create or Destroy is marked again until its ack arrives.

## Which technique on which object, and why

| Object | Technique | Why |
|---|---|---|
| Every capsule, on the server | The server moves it with the keys of its player | The server has the real position, so nobody can send a false one, and hits are decided in one place |
| My own capsule, on a client | Prediction and reconciliation | It has to answer the key at once, not one round trip later |
| The other capsules | Interpolation | Their states arrive late and not at a regular pace, and they have to move smoothly |
| Thrown seeds | Lag compensation | The shooter sees the rivals in the past, so the server has to check the shot in that same past |
| Seeds on the leaves | Only the server creates and destroys them. My client hides the one I land on | Only the server knows if you really landed on it (a hit can make you fall just before), but your own seed should not wait a round trip to disappear |
| The capsule of the host | Nothing | The host is the server, it has no delay to hide |
| Chat, players, start and end of a round | Reliable channel | They cannot be lost, and they are not urgent |

### The server moves the capsules

Clients send their keys, not their position. They send one input per tick, numbered, also when no key is pressed, and it goes in the reliable channel. The server applies one input per tick to each capsule with `Climbing.Move`, the same function the client uses. Everything there counts in ticks and never uses the frame time, so the same state and the same key give the same result on every PC.

When a late packet brings several inputs together, the server lets up to 2 of them wait for the next ticks, so the others still see that capsule move at the normal speed. If more are waiting, they are applied at once. Keys sent before the end of the countdown are ignored.

### Prediction and reconciliation (my own capsule)

`PredictedClimber` applies each key on my PC at once, and keeps the input until the server says it has applied it (the number of the last input comes with the state of the capsule). When a state arrives, we take it, drop the inputs it already includes, and apply again the ones that are still waiting. If the capsule ends up somewhere else than where we were drawing it, the difference slides away in about a tenth of a second instead of jumping.

Because the movement is the same function on both sides, the prediction is almost always right. It is only corrected when something happens that the client could not know: a rival's seed hits you.

### Interpolation (the other capsules)

Each capsule keeps its last 20 states (1 second) with the server tick of each one (`Interpolation`). `RenderClock` draws the others 2 ticks behind the newest state that has arrived, so there is almost always a state before and after the moment on screen. If one packet is lost, the next one is already there. The clock follows the packets slowly, so jitter does not make it jump, and it only jumps after a long cut.

The price is that the others are seen about 100 ms plus the latency late. That is why the shots need lag compensation.

### Lag compensation (thrown seeds)

Each seed you take can be thrown once, with a left click towards the mouse. The shot carries where it starts, its direction, the server tick that was on the shooter's screen, and the number of the shooter's last input.

The server waits until it has applied that input. Then it puts every rival back where it was at that tick, using the same 1 second of states, and looks for the first rival on the line. The shooter's PC and the server use the same function for this (`Shooting.FirstHit`). The server also checks that the shooter still has a seed to throw, and that the shot starts near where the shooter has been in the last second. The result goes to everybody in the reliable channel.

### Tells

These hide the time we wait for the server:

- The seed flies the moment you click, and your capsule pulses. It flies at a speed that makes it arrive about when the answer of the server does.
- When the seed reaches the rival, the rival flashes white and squashes. The fall itself comes from the server.
- A message says "You hit X!" to the shooter and "X hit you!" to the one who was hit.
- The seed you land on disappears at once on your screen. If the server does not destroy it within 1 second, it comes back.
- A key pressed up to 0.2 s before landing is kept, and the capsule jumps as soon as it lands.
- Every round starts with a 3, 2, 1 countdown, so the scene has loaded on every PC before anybody can move.
- A capsule shines when its super jump is ready, so the others can see it coming.

## Simulator values we tested

We used the sliders of the F1 overlay, with the same values in every window. The sliders change what that window sends, so with 100 ms the ping is about 200 ms. Most tests were 3 to 6 windows on one PC.

We tested with:

- No lag.
- 100 ms latency, 30 ms jitter and 10 % loss, the values of the statement. Most numbers below are with these.
- 200 ms, 60 ms and 30 % loss.
- 6 players with 30 % loss.
- The host cutting all its packets for 2 seconds, again and again during a round.
- The host's window frozen for 1.5 seconds, and a client's window frozen for 2 seconds.
- A client killed from the Task Manager and opened again, players joining during a round and after it, and two rounds in a row.

What we saw with 100 ms, 30 ms and 10 %:

| What we measured | Result |
|---|---|
| From the key to my capsule moving | 50 to 70 ms, most of it waiting for the next tick. With the server moving the capsules and no prediction it was about 250 ms |
| Corrections of my capsule | 0 when nobody hits you, also with 30 % loss. With seeds flying, a few when you are hit (0 to 4 per round with 6 players throwing) |
| How much the speed of a capsule changes from one frame to the next (lower is smoother) | My own capsule 0.32 to 0.38. The others 0.34 to 0.38 with interpolation, 0.57 without |
| Shots at jumping rivals that looked like hits on the shooter's screen | 107 of 107 counted. Without lag compensation only 52 would have counted |
| The same, with 200 ms, 60 ms and 30 % | 108 of 108 counted, 47 without compensation |
| Keys pressed 160 ms before landing | 74 of 74 jumped. Before we kept the keys, 0 of 31 |
| The seed I land on | Disappears about 300 ms before the server's answer arrives |
| Ghost seeds with the host's link cut 2 s again and again | 0. Before the fix there were 5 on every client |
| Results and world | The same on every screen in every test |

Two numbers in F1 can look strange:

- With the loss slider at 10 %, F1 shows about 19 % of loss. A packet only counts as delivered when its ack comes back, and the ack can be lost too.
- The RTT is about 50 ms more than the ping. The ack of a packet waits for the next packet of the other side, up to one tick. The ping does not count that wait.

We have not tested the game between two different PCs.

## Known bugs

1. A seed thrown just before a long cut can be refused. If the shot arrives at the server more than about 1 second late, the server does not remember where everybody was then, so the shot does not count, although the shooter saw it fly and used the seed. With 2 second cuts, 1 of 8 shots failed in our tests. In our tests with 100 ms, 30 ms and 10 % it never happened.
2. With a very bad network (200 ms and 30 % loss) a seed you land on can appear again for a moment before it disappears. We hide it for 1 second, and the answer of the server can take longer. We saw it a few times with 200 ms and 30 % loss.

Limits that come from how we made the game:

- If the host leaves, the game ends for everybody.
- A window frozen for more than 5 seconds is disconnected.
- After the end of a round the host waits at most 2 seconds for the last keys of everybody.
- After a crash, you can come back with the same name at once only from the same PC. From another PC you have to wait the 5 seconds until the server notices.
- Everybody needs a build of the same version.
- During the game the chat shows the last 5 lines.

## What improved since Deliverable 4

The teacher's comments:

- "A Destroy lost for more than a second would leave a ghost seed." It was true: with the link cut for 1.2 seconds or more after a Destroy, the client kept that seed until the end of the round. Now a Create or a Destroy that was in a lost packet is sent again until it arrives. With the host's link cut 2 seconds again and again, each client ended a round with 5 ghost seeds before the fix and 0 after it.
- The package had files it should not have. We removed the solution files, the test scenes, the Unity tutorial folder, the NatCheck README and the READMEs of the handouts. The scripts are now in folders by topic (`Network`, `Lobby`, `Game`, `Debug`) instead of one folder per lab.

The known bugs of Deliverable 4:

- After a crash, nobody could join with that name for 5 seconds. Now the player can come back after 1 second, from the same PC.
- With 6 players the ranking covered part of the last beanstalk. Now the camera moves so that every beanstalk is next to the ranking.

The limits of Deliverable 4 that are gone:

- The server trusted the state each player sent. Now it moves every capsule itself, with the keys.
- The other capsules were late and had small jerks. Now they are interpolated.
- The chat went over TCP and was only in the waiting room. Now it is reliable UDP, and it also works during the game (Enter).
- GameStart and GameOver were sent several times by hand. Now they go in the reliable channel.

Other problems we found and fixed while doing this deliverable:

- With 30 % loss, about 1 join of every 400 failed with "The server did not answer", because Hello was sent only once a second. Now it is sent every 0.25 seconds.
- If the host's window froze, the round lasted longer for the host. Now the round time does not depend on the frames.
- A perfect player could reach the top of the beanstalk in 22.7 seconds, and there every key made it fall. Now the beanstalk has 150 leaves, and at the top you stay. A perfect robot gets to 135.
- With 6 players the sliders of F1 went off the screen. Now they are at the top of the panel.
- The chat box at the bottom took the clicks aimed at the rivals behind it. Now it lets them through while you are not writing.
- The first key of a round could be lost while the scene was loading. Now there is the countdown.
- We removed the level and Pokemon fields of an old lab from the menu. Now you choose the colour of your capsule there.

## What each member did

- Mario: sequence numbers and acks in every packet, with the RTT and the loss in F1. The server moving every capsule with the keys of each player. Prediction and reconciliation of your own capsule.
- Didac: the menu without the level and the Pokemon, with the colour of the capsule. One replication manager per client and the fix of the ghost seed. Throwing seeds with lag compensation. The final review: the camera, the HUD in its own class, and the bugs of the list above.
- Ton: cleaning the project and the folders by topic. The reliable channel over UDP and the chat without TCP. Interpolation of the other capsules. The countdown, the chat during the game and the tells. This report and the README.
