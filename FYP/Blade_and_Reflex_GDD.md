# Blade & Reflex: Game Design Document

## 1. Game Overview

Blade & Reflex is a single-player, third-person sword-duelling game where winning depends on timing, positioning and reading the opponent, not on button mashing. The player fights a series of one-on-one duels against AI opponents that react to how the player fights, ending in a boss encounter.

| Item | Detail |
|----|----|
| Title | Blade & Reflex: A Frame-Precise Melee Combat System for Single-Player Duels |
| Genre | Action, melee duelling (Souls-like combat, no open world) |
| Platform | PC (Windows) |
| Engine | Unity, C# for all gameplay systems, Animator Controller and Animation Events for animation timing, Unity UI for the HUD |
| Perspective | Third-person with lock-on camera |
| Players | Single-player |
| Target audience | Players of Sekiro, For Honor and Nioh; ages 16+ |
| Vertical slice length | About 15 to 20 minutes: 3 duels plus a boss |
| Inspirations | Sekiro: Shadows Die Twice (parry and poise), For Honor (directional guard), Absolver and Sifu (duel structure) |

**Research question.** Can precise timing, positioning and decision-making create deeper combat than reflex-based spam, and can enemy AI react meaningfully to that skill expression?

## 2. Design Pillars and Core Loop

Every feature in the game must support at least one of four pillars; anything that does not is cut.

1. **Skill over stats.** Outcomes come from timing and positioning. No gear or levelling can replace a well-timed parry.
2. **Readable combat.** Every attack is telegraphed by animation, sound and a clear direction, so a loss always feels earned.
3. **Risk and reward through stamina.** Attacking, blocking and dodging all cost stamina. Overcommitting leaves the player exposed.
4. **Opponents that adapt.** Enemies read the player's stance, stamina and recent habits, and punish predictable play.

### Moment-to-moment loop

1. Observe the enemy's stance, stamina and wind-up.
2. Choose a response: attack, block, parry, dodge or feint.
3. Commit, spending stamina.
4. Resolve: the hit lands, is blocked, is parried or is dodged.
5. Punish with a riposte after a parry, or with free hits while the enemy is staggered. Otherwise recover stamina.
6. Repeat until one fighter's health reaches zero.

### Session loop

Main menu, then Duel 1, Duel 2, Duel 3, then the boss, then the result screen. Losing a duel restarts that duel immediately so the player can iterate on what they learned.

## 3. Player Mechanics

The player controls one swordsman with weighty, deliberate movement. Movement only needs to be good enough to support combat, so it stays simple.

| Mechanic | Behaviour |
|----|----|
| Walk / run | Analogue speed. Running drains no stamina but cannot be combined with blocking. |
| Lock-on | Toggles a target. The camera frames both fighters and the player strafes around the enemy. |
| Dodge / roll | Short roll with about 250 ms of invulnerability. Costs stamina. |
| Guard direction | While locked on, the right stick or mouse flick selects Left, Right or Top. Attacks and blocks use this direction (light attacks while not locked on alternate sides instead). |
| Light attack | Fast, low stamina, short punish window if blocked. While locked on, the guard direction picks the swing (one per direction); otherwise light attacks alternate between the left and right swings. |
| Heavy attack | Slow wind-up, high stamina, high poise damage. |
| Block | Hold to guard in the chosen direction. Blocking the wrong direction means the hit lands. |
| Parry | Tap block just before impact (see Section 4). |
| Feint | Cancel an attack during its wind-up (see Section 4). |

### Controls (initial mapping)

| Action | Keyboard and mouse | Gamepad |
|----|----|----|
| Move | W A S D | Left stick |
| Camera | Mouse | Right stick (free camera only) |
| Lock-on toggle | Tab | Right stick click |
| Guard direction | Mouse flick | Right stick (while locked on) |
| Light attack | Left mouse button | Square / X |
| Heavy attack | Hold left mouse button | Hold Square / X |
| Block / parry | Right mouse button | L1 / LB |
| Dodge | Space | Circle / B |
| Feint | Right mouse button or Space during wind-up | L1 / LB or Circle / B during wind-up |
| Pause | Esc | Options / Menu |

## 4. Combat System

The combat system is the project's main technical contribution. All numbers below are starting values to be tuned during playtesting.

### Directional attacks and blocks

Every attack and block uses one of three directions: Left, Right or Top. A block only stops an attack from the matching direction. A wrong-direction block still reduces damage slightly but costs extra stamina.

### Stamina

Both fighters have 100 stamina. It regenerates at 15 per second, only while the fighter is idle or walking (not running, attacking, blocking, rolling, stunned or staggered), and only after 0.8 seconds without spending or acting. At zero stamina the fighter cannot attack or dodge, and blocks break instantly.

### Poise and stagger

Both fighters have 100 poise. Hits, blocked heavy attacks and parries reduce it. At zero poise the fighter is staggered for 1.5 seconds and takes bonus damage, then poise resets.

### Parry and riposte

Pressing block within the parry window (150 to 200 ms before impact, set by animation events) deflects the attack with no stamina loss. A successful parry removes 40 poise from the attacker and opens a 1.2 second riposte window where the player's next light attack deals double damage.

Pressing block always opens a 180 ms parry window, so a tap is enough and holding block is never punished: if block is still held when the window closes it carries on as a normal block. A parry is missed only when block was let go and the window closed with nothing parried (unless a hit closed it, see below).

A missed parry has a 400 ms recovery before block or parry can be used again and costs 10 stamina. Attacking or rolling after a tap closes the window early and also counts as a miss (the attack or roll still happens), so neither is a free way out of a badly timed parry. Being hit during the window is not a miss, since the hit is already the punishment. Pressing again while a window is open or during that recovery opens no new window, so mashing block cannot keep the window open; block still held when the recovery ends goes up as a normal block.

A riposte is a light attack started inside the riposte window. Only its damage is doubled, not its poise damage, and the bonus stacks with the stagger bonus. One parry gives one riposte: the window is used up even if the riposte misses or is blocked. Heavy attacks and rolls neither get the bonus nor use it up, being hit loses it, and another parry starts the window again. A fighter whose attack is parried reels with its guard down for 1.8 seconds, long enough for any riposte started in time to land; the riposte ends the reel. This applies to the player and the enemies alike; the training dummy reels for the full 1.8 seconds even when it is hit.

### Feints

An attack can be cancelled into a block or dodge during its wind-up. A feint costs half the attack's stamina. This lets the player bait enemy blocks and parries, and lets enemies do the same to the player.

The attack's full cost is paid when it starts, and a feint gives half of what was paid back. Feinting into a dodge also costs the dodge's own stamina. Once the blade is dangerous (the active window) the attack can no longer be cancelled. Block, parry and dodge work straight after a feint (block and parry not while still recovering from a missed parry), but no new attack can start for 200 ms. An enemy can also feint without blocking or dodging: it just stops the swing. The block press that feints does not open a parry window, so tapping block to feint is never a missed parry; if block is held, the guard goes up as a normal block. Feinting a riposte uses the riposte up.

### Hit detection

Damage comes from the weapon, not from animation timing alone. Hits are decided by maths on positions the game already holds, not by Unity's physics engine: no colliders, rigidbodies, triggers or physics queries are used for combat. Each swing can hit a given target once.

**Model.** The blade is a line segment from the hilt point to the tip point, read from two skeleton bones each frame, with a small thickness. Each fighter's body is a set of capsules (head, torso, arms, legs) stored as data and positioned from skeleton bones. A capsule is a line segment plus a radius.

**Each frame during the active window:**

1. Read the blade segment now and in the previous frame.
2. Split the movement between the two poses into sub-steps, enough that the blade tip never moves more than one capsule radius per step, so fast swings cannot skip past a target.
3. At each sub-step, find the shortest distance between the blade segment and each body capsule's segment.
4. If that distance is no more than the blade thickness plus the capsule radius, the swing hits that capsule.
5. Check the defender's state (dodging, blocking, parrying) and guard direction to decide the result. Blocks and parries depend on timing and direction, not on blades touching.
6. Record the target so one swing hits it only once.

**Why calculated rather than collision.** The result does not depend on frame rate or the physics step, it can be unit tested with fixed inputs, and every hit can be explained and drawn in a debug view. The maths lives in a pure C# class (`HitMath`) with no Unity physics calls, and `HitCalculator` feeds it bone positions each frame after animation has updated.

### Frame data (initial values)

| Action | Start-up (ms) | Active (ms) | Recovery (ms) | Stamina cost |
|----|----|----|----|----|
| Light attack | 300 | 120 | 350 | 15 |
| Heavy attack | 600 | 150 | 550 | 30 |
| Dodge | 0 | 250 (invulnerable) | 300 | 20 |
| Parry window | n/a | 150 to 200 | 400 on a miss | 0 on success, 10 on a miss |
| Riposte window | n/a | 1200 to start a light attack | n/a | 15 (the light attack) |
| Block (per hit) | n/a | held | n/a | 10 plus 0.5 per damage point |
| Feint cancel | up to end of start-up | n/a | 200 | 50% of the attack's cost |

## 5. Enemy AI

Enemies choose actions by scoring them against the player's current state, so they fight differently depending on how the player behaves. The AI is a C# finite state machine for what the enemy is doing (idle, approach, attack, block, retreat, staggered) plus a utility scorer that picks the next action.

### What the AI reads

- Player stamina and poise (low stamina makes the player vulnerable)
- Player's current state and guard direction
- Distance and angle to the player
- Last five player actions, to detect spam (for example the same attack three times in a row)
- The enemy's own stamina, poise and health

### How it decides

Each tick the scorer rates every available action (attack left, attack right, attack top, block, parry attempt, feint, retreat, wait). Scores are weighted by the archetype's personality and the inputs above, and the highest score wins. An action that cannot work at that moment (out of range, facing away, or no stamina for an attack, feint or block) scores zero, and equal scores are settled at random so an enemy does not favour one side. A reaction delay of 200 to 400 ms is added before the enemy responds to a player action, so the AI stays beatable and difficulty can be tuned with a single value. An enemy whose stamina runs out is winded: it cannot attack, block or feint until 40% of its stamina is back, which gives the player a clear chance to punish it. After two hits in that state it gets this stamina back at once and guards, so it cannot be hit until it dies without a chance to defend itself. After an attack an enemy sometimes (40% of the time for the Brawler) pauses for a second and holds its guard.

### Archetypes

| Enemy | Behaviour | How the player beats it | What it teaches |
|----|----|----|----|
| The Brawler | Aggressive, chains light attacks, ignores its own stamina | Block or dodge the chain, then punish when its stamina empties | Stamina management |
| The Warden | Defensive, blocks the player's last-used direction, counters spam | Vary attack direction, use heavy attacks to break poise | Directional mix-ups |
| The Trickster | Feints often, tries to bait early parries | Wait for the real swing, parry late | Parry timing and patience |
| The Champion (boss) | Uses all three behaviours in two phases, adds one unblockable attack | Combine every skill from the previous duels | Mastery |

### Boss phases

Phase 1 (100% to 50% health) mixes Brawler and Warden behaviour. Phase 2 (below 50%) adds Trickster feints and a telegraphed unblockable attack that must be dodged.

## 6. Game Structure and Level Design

The game is one short, replayable gauntlet in a single arena. Content is kept small on purpose so that time goes into combat quality.

### Flow

1. Main menu (Play, Settings, Quit)
2. Duel 1: The Brawler
3. Duel 2: The Warden
4. Duel 3: The Trickster
5. Boss: The Champion
6. Result screen with stats (time, parries landed, deaths) and a Play Again option

### Arena

One circular stone arena about 20 metres across, with a flat floor and a low wall so the camera never clips. The arena is reused for every duel, with lighting and props changed between fights to give each its own mood. Fighters start about 8 metres apart.

### Win, lose and retry

- **Win a duel:** reduce the enemy's health to zero. A short pause and a health restore lead into the next duel.
- **Lose a duel:** the player's health reaches zero. The same duel restarts within 3 seconds, with no loading screen.
- **Win the game:** defeat the boss, then the result screen appears.

### Out of scope for the vertical slice

Open world, inventory, equipment, levelling, multiple weapons, online play.

## 7. UI/UX and HUD

The HUD stays minimal so the player watches the opponent, not the screen edges. Clarity of feedback matters more than decoration, because timing-based combat is only fair if the player can read what happened.

### Combat HUD

| Element | Location | Purpose |
|----|----|----|
| Player health bar | Bottom left | Remaining health |
| Player stamina bar | Under health | Shrinks on every action, flashes when empty |
| Enemy health and poise bars | Top centre | Shows how close the enemy is to defeat or stagger |
| Guard direction indicator | Around the lock-on reticle | Shows the chosen Left, Right or Top guard |
| Enemy attack telegraph | On the enemy's weapon | Brief glow at the start of an attack, so players can learn the timing |

### Feedback cues

| Event | Visual | Audio |
|----|----|----|
| Successful parry | White spark and short screen flash | Sharp metallic ring |
| Blocked hit | Small sparks, blade recoil | Dull clang |
| Hit landed | Brief hit-pause of 3 to 5 frames, camera shake | Impact thud |
| Stagger | Enemy poise bar flashes, stumble animation | Grunt, low sting |
| Stamina empty | Stamina bar pulses red | Heavy breathing |

### Menus

Main menu, pause menu and result screen. Settings cover volume, mouse and stick sensitivity, and control remapping. Menus work with both keyboard and mouse and a gamepad.

## 8. Art, Animation and Audio

Art and audio are kept deliberately light so that animation quality, which carries the combat feel, gets the most time.

### Visual direction

Stylised, slightly gritty medieval look with a limited palette: stone greys, warm torchlight and one accent colour per enemy so each duel feels distinct. Characters and the arena use licensed or free asset packs where possible. The arena is built from Poly Haven models and textures (CC0, free to use without credit). Open question: which asset packs and licences are allowed under the course rules (the Paladin character and its animations currently come from Mixamo, the arena from Poly Haven).

### Animation

Combat animations are the priority and are tuned by hand to match the frame data in Section 4.

- **Per fighter:** idle, walk and run (strafe in four directions), dodge, block in three directions, parry, stagger, death
- **Attacks:** light and heavy in three directions each, with clear wind-up poses
- **Feints:** reuse the wind-up of each attack, with a cancel animation
- **Boss:** one unblockable attack and a phase-change animation

Animation Events mark the start and end of each attack's active frames, the parry window and the cancel window, so gameplay timing always comes from the animation itself.

### Audio

- Sword clashes, parries, hits, whooshes and footsteps
- Short tension music for duels and a longer track for the boss
- Stinger sounds for stagger, stamina empty and victory

Audio cues double as gameplay information, so the parry ring and the stagger sting must stand out from the rest of the mix.

## 9. Technical Design

The game is built in Unity with C#. Player and enemies share one combat core so that every rule (stamina, poise, parry) is written once and tested once. All tuning values live in ScriptableObjects, so balancing never needs a code change.

### Main classes

| Class | Responsibility |
|----|----|
| FighterController (MonoBehaviour) | Base for PlayerController and EnemyController: shared movement, and the block, attack and guard orders for CombatStateMachine |
| CombatStateMachine | States: Idle, Attacking (start-up, active, recovery), Blocking, Parrying, Dodging, Staggered, Dead. Validates every transition |
| StaminaComponent | Spending, regeneration delay and regeneration rate |
| PoiseComponent | Poise damage, stagger trigger and reset |
| HitCalculator | Reads blade and body-capsule positions from bones each frame, calls HitMath during active frames and reports hits once per swing |
| AnimationEventRelay | Receives Animation Events and forwards them as C# events (active start/end, parry window, cancel window) |
| PlayerController | Reads the Input System, handles movement, lock-on and guard direction |
| LockOnCamera | Drives a free camera and a lock-on Cinemachine camera (which keeps both fighters in view), blended by the Cinemachine Brain |
| EnemyController | The enemy's body: carries out commands (approach, retreat, attack, guard, parry, feint) but decides nothing |
| EnemyBrain | Reads player state through a reaction delay, scores actions and sends commands to EnemyController |
| AttackData, FighterStats, EnemyProfile (ScriptableObjects) | Frame data, stat values and archetype weightings |

### Key technical decisions

- **Animation drives timing.** Animation Events mark attack, parry and cancel windows, so the hit window always matches what the player sees.
- **Calculated hit detection.** Hits come from segment-to-capsule distance maths in a pure C# class, with no colliders or physics queries, and sub-stepping stops fast swings missing a target.
- **Same rules for everyone.** The player and enemies use the same combat components, so the AI plays by the same stamina and poise rules.
- **Data-driven tuning.** Frame data and AI weights are ScriptableObject assets that can be changed in the Inspector during play mode.
- **Debug tools.** An on-screen overlay shows each fighter's state, stamina, poise and the enemy's top-scored action, to speed up AI tuning and to produce evidence for the report.

### Packages

Input System, Cinemachine, TextMeshPro, and the Unity AI Assistant for development only (Section 13). Version control with Git and Git LFS for large assets.

## 10. Development Schedule

The project runs over six months, with a playable (if rough) combat loop by the end of Month 3 and no new features in the final month.

| Month | Milestone | Deliverable | Done when |
|----|----|----|----|
| 1 | Movement and basic combat | Character controller, lock-on camera, one attack, training dummy, calculated hit detection | Player can lock on and land a hit that deals damage |
| 2 | Directional combat and stamina | Three guard directions, stamina, poise and stagger, basic HUD | Direction and stamina visibly change the outcome of a fight |
| 3 | Parry, riposte and feints | Parry window, riposte, attack cancelling, feints | Parry and riposte loop works reliably against the dummy |
| 4 | Reactive enemy AI | Brawler, Warden and Trickster behaviours, AI debug overlay | Each enemy feels different and reacts to player habits |
| 5 | Content and boss | Arena, duel sequence, boss, menus, audio, retry flow | Full run from menu to win screen is playable |
| 6 | Polish, balance and testing | Playtests, tuning, hit-pause and VFX, gameplay video, written report | Final build and report submitted, with the last week reserved for fixes only |

**Rule of thumb.** If Month 3 runs late, cut feints before cutting the parry system, since the parry is the core hook.

## 11. Risks and Scope Cuts

The biggest risk is that combat tuning and animation take longer than planned, especially in Month 3.

| Risk | Likelihood | Impact | Mitigation |
|----|----|----|----|
| Parry and feint system overruns Month 3 | High | High | Prototype in isolation first; cut feints before parry |
| Animations do not match gameplay timing | Medium | High | Use Animation Events for all windows; start with placeholder animations and swap later |
| AI feels unfair or too easy | Medium | Medium | Single tuning value for reaction delay; AI debug overlay; test early in Month 4 |
| Scope creep (extra enemies, bigger level) | High | Medium | Pillars list in Section 2; no new content after Month 5 |
| Lost work or broken build | Low | High | Git with daily commits and a tagged build each month |
| Not enough playtesters | Medium | Medium | Recruit testers by Month 4; accept 5 as the minimum |
| AI-generated code contains subtle errors or is not understood | Medium | High | Unit tests, play mode checks, and nothing kept until the developer can explain it (Section 13) |

### Cut order if time runs short

1. Feints for the player (enemies keep theirs)
2. Heavy attack variations
3. Boss phase 2
4. Gamepad support
5. Per-duel lighting changes

## 12. Testing and Evaluation

Evaluation answers the research question: does the combat reward skill, and does the AI react to it? It combines logged gameplay data with short player questionnaires.

### Method

1. Run informal tests with 2 to 3 peers each month from Month 2, to catch feel problems early.
2. In Month 6, run structured sessions with at least 5 testers, split between players who know this genre and players who do not.
3. Give no instructions beyond the on-screen controls, and observe where players struggle.
4. After each session, testers fill in a short questionnaire (1 to 5 scale) and give written comments.
5. Tune the build between sessions and record what changed and why, for the report.

### Metrics logged by the game

| Metric | What it shows | Starting target |
|----|----|----|
| Parry success rate | Whether the parry window is learnable | 30% to 60% for new players by the third duel |
| Average duel length | Pacing and difficulty | 60 to 120 seconds |
| Deaths per duel | Fairness of each enemy | 1 to 4 on average |
| Win rate per archetype | Relative difficulty of enemies | Brawler higher than Warden, Warden higher than Trickster |
| Stamina-empty events | Whether players manage stamina | Falls over successive duels |
| Attack direction variety | Whether the Warden's counter-spam AI changes behaviour | Rises after the Warden duel |

### Questionnaire topics

Combat feel, fairness of deaths, clarity of parry feedback, enemy variety, whether the AI felt like it was reacting to the player, and overall enjoyment. Targets above are initial guesses and will be revised after the first round of testing.

## 13. Use of AI

AI appears in this project in two unrelated ways: AI tools help build the game, and the game will have AI opponents. AI use is declared openly in this document and in the final report.

### AI in the game

The enemy AI in Section 5 is designed as hand-written rules, not machine learning or generative AI, and is being built in Month 4 (the first enemy, the Brawler, now chooses its own actions; the Warden, the Trickster and the debug overlay are still to come). Every enemy decision will be traceable through the debug overlay (Section 9), which shows each fighter's state, stamina and poise and the enemy's top-scored action. No AI model runs while the game is being played; the Unity Inference Engine package is installed in the project but is not used by any game code.

### AI tools used in development

| Tool | What it is | How it is used |
|---|---|---|
| Claude (Anthropic, chat app) | An AI chat assistant | Used for the early work, with Claude Code: helping write this design document and the first code |
| Claude Code (Anthropic) | An AI coding assistant that works in the project's Git repository | Writes code and unit tests, reviews code, helps edit this document, and keeps the project's technical notes up to date |
| Unity AI Assistant | Unity's AI package for the Editor. Only its Editor link is used: it lets AI tools work with the Unity Editor through the Model Context Protocol (MCP), a standard way for AI tools to control other programs | Lets Claude Code compile scripts, read the Unity console, run the unit tests and step through play mode, so changes are checked in the real game, not only on paper |

### What AI is used for

This table records all AI-assisted work so far. It is updated each month, and the final report gives the complete record.

| Month | Work | What AI did | What the developer did | How it was checked |
|---|---|---|---|---|
| 1 | This design document (Sections 1 to 12) | Helped write and edit the text | Gave the instructions, reviewed and accepted the text | Developer's review |
| 1 | Movement, camera and first combat state machine (`PlayerController`, `ThirdPersonCamera`, `CombatStateMachine`) | Helped write the code (the camera was later replaced by `LockOnCamera`) | Set the requirements, reviewed and accepted the result | Developer's play testing in Unity |
| 1 | Health, blocking and training dummy (`Health`, block and hit reactions, `TrainingDummy`) | Helped write the code, the editor menu and the Animator block and hit states; moved rolls and attack steps from root motion into code; added a first hit check (later replaced) | Set the requirements, reviewed and accepted the result | Developer's play testing in Unity |
| 1 | Hit detection maths (`HitMath`) | Wrote the code and its 32 unit tests from the rules in Section 4 | Set the requirement, reviewed and accepted the result | Unit tests pass in Unity |
| 1 | Blade and body hit detection (`HitCalculator`, `HitBody`) | Wrote the components, connected them to the combat state machine in place of the old hit check, added an editor menu to set them up, measured the sword model to place the blade on the sword bone, and set up the scene | Set the requirement, reviewed and accepted the result | Checked in play mode against the training dummy: one hit per swing |
| 1 | Lock-on, strafing and camera (`PlayerController` lock-on, `LockOnCamera`, `LockOnReticle`, an editor set-up menu) | Wrote the lock-on targeting and strafe movement, the Cinemachine free and lock-on camera rig, a placeholder reticle, and a menu that builds the rig and a 2D movement blend tree; measured the walk-back and strafe clips' travel speeds so the feet don't slide; set up the scene | Set the requirements (Sections 3 and 9); when asked, chose Cinemachine and chose to add strafe animations; reviewed and accepted the result | Compiles with no warnings; checked in play mode against the training dummy (locking on and off through the method the Tab key calls, turning to face the target, strafing around it including diagonals at walking speed, walking back, no running while locked, an attack while locked on dealing damage); separate AI correctness and quality reviews. Later play mode check: the lock holds with the target at 19 m and breaks at 25 m (break range 20 m), and breaks when the target dies or its `HitBody` is disabled |
| 1 | Animation variety (idle, attacks, hit reactions) | Measured the project's spare clips (sword-tip speed for attack timing, travel speed, which clips were duplicates), wrote the code that cycles idles, chains three light swings and adds a held heavy attack, and an editor menu that builds the Animator states and places each light clip's Animation Events; after the developer reported a sliding idle, baked the idle clips' root movement into the pose | Asked for more idle, attack, run, block and dodge animations (run, directional block and dodge variants were not built: no suitable clips, or they need guard directions); reviewed and accepted the result | Compiles; checked in play mode against the training dummy (light swings 1, 2, 3 in turn, each dealing damage from sword range; the chain restarting after a pause; the heavy attack dealing its higher damage; random hit reactions; the idle changing while standing still; planted-foot sliding in the idles measured before and after the fix, from up to 3.6 m per loop to under 0.5 m); separate AI correctness and quality reviews. Not yet tested: the block-reaction variants, the gamepad attack button, the heavy attack's step distance |
| 1 | Movement controls matched to this document (Section 3 controls table) | Changed free movement from turning the player with the mouse to W A S D / left stick moving relative to the camera (rolls too), with the mouse / right stick orbiting the camera; kept lock-on movement unchanged | Asked for the movement controls to match this document; reviewed and accepted the result | Compiles; checked in play mode (D, S, A and W move right, back, left and forward relative to the camera and turn the player that way while the camera stays put; Shift runs at 3.95 m/s; locked-on strafing and walking back unchanged); separate AI correctness and quality reviews. Not yet tested: turning the camera with the mouse or right stick (could not be simulated), the roll direction relative to the camera, gamepad movement |
| 1 | Small fixes | Replaced a Unity function deprecated in Unity 6.6 (`FindFirstObjectByType`) | Asked for the fix | Compiles with no warnings |
| 2 | Combat rules for guard directions, stamina, poise and stagger (`GuardMath`, `StaminaPool`, `PoisePool`, `DefenceRules`) | Wrote the rules from Section 4 as pure code, with their unit tests; chose the starting values Section 4 leaves open (wrong-direction guard: 75% damage and 1.5 times the block cost; blocked heavy attacks: half their poise damage; staggered fighters take 1.5 times damage; poise regenerates at 10 per second after 3 seconds without poise damage; an action or block is allowed while any stamina is left) | Asked for Month 2 to be built; reviewed and accepted the result | Unit tests pass in Unity (81 in total); separate AI correctness and quality reviews (they found that a wrong-direction guard at zero stamina took less damage than a right-direction one; fixed and tested) |
| 2 | Guard directions, stamina, poise and HUD in the game (`StaminaComponent`, `PoiseComponent`, `CombatHud`; changes to `CombatStateMachine`, `PlayerController`, `Health`, `TrainingDummy`) | Connected the rules to the player and the training dummy; made the guard direction pick the light swing after measuring which way each slash clip swings; gave the dummy a changing guard and directional strikes with markers; built the HUD with Unity UI in place of the earlier debug bars and reticle; added editor menus to set it all up; after the reviews, fixed four small problems they found | Asked for Month 2 to be built; reviewed and accepted the result | Compiles with no warnings; unit tests pass; separate AI correctness and quality reviews; play mode checks against the training dummy, run by an editor script rather than by hand (a block costs it 20 stamina, an attack from another side does 75% damage and costs it 30, its guard breaks at zero stamina, heavy attacks stagger it for 1.5 seconds with 1.5 times damage, the guard goes back to Top on unlocking, empty bars show no fill). Not yet tested: playing by hand; a blocked heavy attack staggering the player (no enemy makes heavy attacks yet) |
| 2 | Stamina regeneration change (`StaminaPool`, `StaminaComponent`, Section 4) | Changed the rule so stamina only regenerates while idle or walking, with the wait restarting after each action, added unit tests, and connected it to the player and the dummy | Found in play testing that stamina came back too fast and during attacks; set the new rule; chose to lower the rate from 25 to 15 per second | Unit tests pass in Unity |
| 2 | Training dummy stops regaining stamina while guarding (`TrainingDummy`) | Made the dummy's guard pause its stamina regeneration, like the player's block; since it guards whenever it waits, added a rest: with no stamina left it lowers its guard, stops attacking and turns green until half its stamina is back | Found in play testing that the dummy regained stamina while holding its guard, so it rarely ran out; asked for its guard to stop regeneration like the player's block | Compiles with no warnings; separate AI correctness and quality reviews; play mode check against the training dummy, run by an editor script rather than by hand (while guarding, its stamina stayed at 60 for 3 seconds; at zero its guard dropped and stamina came back at 15 per second; its guard went back up at 50, half of full; a hit while it rested did full damage; it did not strike while resting). Not yet tested: playing by hand |
| 2 | Animation clips for the roll, stagger and light swings; alternating light swings (`AnimationVarietySetup`, the player Animator, `CombatStateMachine`) | Searched Mixamo and the Unity Asset Store for roll, dodge and stagger clips, downloaded and measured several (travel distance, timing, blade-tip path) and wired them in for trial; measured the spare swing clips to find another overhead cut; made light attacks take turns between the left and right swings while not locked on; removed the downloaded clips that were rejected (the two rejected swing clips were already in the project and are now unused) | Judged each clip in play and rejected the new rolls and staggers, so the original dive roll and the hit-reaction placeholder for stagger stay; rejected the overhead clip used for the top swing and one alternative, so the top swing reuses the right swing until a better clip is found (the game still treats it as a top attack; only the animation is a stand-in); asked for each attack click to show a different swing | Compiles with no warnings; separate AI correctness and quality reviews; developer's play testing in Unity |
| 3 | Parry timing rule (`ParryWindow`, Section 4) | Wrote the parry window as pure code with 24 unit tests; chose what Section 4 leaves open: a 180 ms window opened by every block press, a tap is enough, one press parries one attack, holding block through the window is a normal block with no penalty, and only a released block that parried nothing counts as a miss (400 ms with no new window) | Asked for Month 3 to start with the parry rules, built bit by bit; reviewed and accepted the result | Unit tests pass in Unity (107 in total); separate AI correctness and quality reviews (they found that adding up frame steps could keep the window open one frame too long; fixed and tested). Put into the game in the next row |
| 3 | Parry in the game (`DefenceRules` Parried result, `IParry`, `CombatStateMachine`, `Health`, `TrainingDummy`) | Connected the parry window to hit resolution and to the player: every block press while idle opens the window, and an attack arriving inside it on the guarded side is parried, with no damage or stamina loss and 40 poise damage to the attacker. Chose what Section 4 leaves open: heavy attacks can be parried, a parry works with empty stamina, it needs the attacker in front, it can't happen while staggered, and a wrong-side parry counts as a wrong-direction guard if block is held, or a full hit if it was only tapped. Added a parried colour (cyan) on the training dummy (at 40 poise per parry, about three parries stagger it) and 14 new unit tests | Chose to build the parry into the game next, so it can be tested in play; reviewed and accepted the result | Unit tests pass in Unity (121 in total); separate AI correctness and quality reviews (they found that a block reaction could stay queued after a quick parry and play on the next block, and that the window lost one frame on the press frame; both fixed). Play tested by the developer against the training dummy: the parry works. The cost of a miss was added in the next row |
| 3 | Cost of a missed parry (`ParryWindow`, `CombatStateMachine`, Section 4) | Made a missed parry cost 10 stamina and keep the guard down for its 400 ms recovery. Proposed what Section 4 left open: a tap cut short by an attack or roll counts as a miss, being hit during the window does not, and block held past the recovery goes up as a normal block. Added 5 unit tests | Accepted the proposed rules for a tap cut short by an attack, a roll or a hit, and asked for it to be built | Unit tests pass in Unity (126 in total); separate AI correctness and quality reviews; play mode checks run by an editor script with a virtual gamepad rather than by hand (a miss costs 10 stamina, also when a roll or light attack cuts the tap short; the guard stays down for 0.4 seconds, then goes up if block is held; a held block, a parry and a hit during the window cost nothing extra; a miss at zero stamina still has its recovery). Play tested by the developer: it feels good |
| 3 | Riposte (`RiposteWindow`, `CombatStateMachine`, `TrainingDummy`, Section 4) | Wrote the riposte: a parry opens a 1.2 second window in which the next light attack deals double damage. Chose what Section 4 leaves open: the attack only has to start inside the window, one parry gives one riposte even if it misses, poise damage is not doubled, heavy attacks and rolls neither get the bonus nor use it up, and being hit loses it. Made the training dummy reel with its guard down for 1.8 seconds after a parry. Added 11 unit tests | Asked for the next stage of Month 3 and for it to be tested through the Unity MCP connection | Unit tests pass in Unity (137 in total); play mode checks run by an editor script with a virtual gamepad rather than by hand (a riposte deals 40 and a plain light attack 20; 60 on a staggered dummy; no bonus when late, for a heavy attack, after being hit, or after a riposte that missed). They found that a riposte started late in the window met the dummy's guard, so its reel was made longer. Separate AI correctness and quality reviews found that the guard still came back early when the parry itself staggered the dummy, and that the longer reel gave its poise time to come back, so three parries no longer staggered it; both fixed and tested in play mode. Not yet play tested by hand |
| 3 | Feints (`CombatStateMachine`, `PlayerController`, `StaminaComponent`, Section 4) | Wrote the feint: pressing block or roll during an attack's wind-up cancels it and gives back half the stamina paid. Chose what Section 4 leaves open: the 200 ms recovery only stops a new attack, the block press that feints opens no parry window, and feinting a riposte uses it up. Added the Animator transitions out of each attack (there is no separate cancel animation yet) and 3 unit tests | Asked for the next stage of Month 3 and for it to be tested through the Unity MCP connection | Unit tests pass in Unity (140 in total); play mode checks run by an editor script with a virtual gamepad rather than by hand (light and heavy attacks feinted into block, and a light attack into a roll, cost half and never hit; no feint once the blade is active; an attack tapped straight after a feint is refused and a later one lands; half of what was paid is returned when stamina runs out; a feinted riposte loses its bonus); separate AI correctness and quality reviews found only minor points. The dummy does not react to feints. Not yet play tested by hand |
| 4 | Enemy decision scorer (`ActionScorer`, `ActionHistory`, Section 5) | Wrote the rules that score each enemy action, the memory of the player's last five actions, and 70 unit tests. Chose what Section 5 leaves open: the starting score values, which side an enemy guards, and that an action that cannot work scores zero | Asked to start Month 4 with the decision scorer | Unit tests pass in Unity (210 in total). Separate AI correctness and quality reviews found that a tired enemy would stand still in front of an attack, that an enemy could stay behind its guard just out of reach and never close in, and that an enemy guarding the last-used side would switch to the right side in the middle of a swing; all fixed, with tests added. No enemy used it at that point, so it was not play tested |
| 4 | Enemy body (`FighterController`, `EnemyController`, `EnemyDrill`, `CombatStateMachine`, Sections 4 and 9) | Moved the movement shared by player and enemies out of `PlayerController` into a base class, so an enemy runs on the same combat, stamina and poise code; wrote the enemy's commands (approach, retreat, attack, guard, parry, feint), a temporary fixed routine to try the basic ones (approach, attack, guard, retreat), and a menu item that adds an enemy. Chose that any fighter whose attack is parried reels for 1.8 seconds, as the dummy did | Asked for the enemy body as the next part of Month 4 | All 210 unit tests pass; scripted checks in Play Mode (movement, attacks at each side and distance, blocks, parries and ripostes both ways, feints, the 1.8 s reel) corrected the stopping distance to 1.3 m and the scorer's attack range to 1.5 m; two AI review rounds fixed a wrong sentence in Section 4 and small traps in the commands. Not yet confirmed by hand play |
| 4 | Enemy brain and the Brawler (`EnemyBrain`, `EnemyProfile`, `OpponentWatcher`, `ReactionDelay`, Section 5) | Connected the scorer to the enemy's body in place of the fixed routine: watching the player, a reaction delay of 200 to 400 ms, timed parries, feints, and a profile asset for each enemy type. Chose what Section 5 leaves open: the Brawler's weights (it never parries, feints or retreats), that an enemy with empty stamina is winded until 40% is back, and how parries are timed. After the user's first play test, limited the winded state to two hits and added guarding pauses between attacks. Added 12 unit tests | Asked for the enemy AI brain to be built; played it, noticed that the enemy hardly blocked, and approved both changes | Unit tests pass in Unity (222 in total); three fights of about 50 seconds in Play Mode against a player controlled by a script (the Brawler closes in, chains attacks from different sides, runs out of stamina and rests about 3.5 seconds, and was hit while winded; with a test personality it also parried, riposted, feinted, backed away and was fooled by feints). Separate AI correctness and quality reviews and the play checks found that it tried to parry the same attack twice and lost its riposte; fixed and checked again. The user's play session showed 12 of 17 hits landing on a winded enemy that could not recover; after the change, in five scripted rounds of non-stop attacks it recovered after two hits and blocked the next swing every time. The changed version is not yet confirmed by hand play |
| 5 | Arena (`ArenaSetup`, `TorchFlicker`, `Arena.unity`, Section 6) | Searched the web for arena assets and compared licences and style; downloaded four free CC0 assets from Poly Haven (stone fort kit, castle door, statue, cobblestones); wrote the menu item that builds the arena from them, with the floor, low wall, pillars, braziers and dusk lighting | Asked for the map before the rest of Month 4, and approved the assets before they were downloaded | Scripted check in Play Mode: the low wall stops the player on every side and the camera stays clear of the props; looked at screenshots and fixed gaps between the walls, open doors and weak flames. Not yet confirmed by hand play |
| 5 | Slippery movement (`FighterController`, `LockOnSetup`, the walk, run and strafe clips) | Measured how far the planted foot slides and how far the player drifts when stopping and turning; found that the import settings turned the strafe clips so the legs walked about 70 degrees away from the movement; made the clips keep their own direction, turned on foot IK, shortened the speeding-up and stopping times, and fitted the collision capsule to the body (the fighters had been floating 4 to 8 cm above the floor) | Play tested the arena, reported that the player felt slippery and suggested making the collision body smaller | Measured again in Play Mode: a run now stops within 0.17 m (was 0.37 m); strafing right, the worst case, slides 0.2 m/s (was about 1.1 m/s); both measured before the capsule was changed. With the new capsule the feet touch the floor, the low wall still stops the player and the enemy still lands its attacks. Walking diagonally while locked on still slides about 0.6 m/s. Not yet confirmed by hand play |
| 1 | Project notes, Markdown copy and Section 13 | Wrote the technical notes, the Markdown conversion of this document and a draft of this section | Gave the instructions, reviewed and accepted the text | Checked for accuracy against the code and the rest of this document |

No animation or audio in the game is AI-generated, and no image or model generator was used. The Paladin character, its textures and its animations come from Mixamo. The arena's castle walls, towers, doors, statues and stone textures come from Poly Haven (CC0). The arena's simple shapes (floor, low wall, pillars, pedestals, braziers) and its flames are generated by the `ArenaSetup` script, which was written with AI. The training dummy uses Unity's built-in shapes, and the game has no audio yet.

### What stays with the developer

Decisions about the game's design stay with the developer: the concept, pillars, mechanics, numbers and schedule in this document, and the order features are built in. The developer also decides whether each AI suggestion is accepted, changed or rejected. Game feel (timing, weight and fairness) is judged by playing the game and through the playtests in Section 12, not by an AI.

### How AI output is checked

AI output is treated as a draft. From the hit detection work (`HitMath`) onward, before any of it is kept:

1. The code is compiled in Unity and the unit tests are run.
2. Gameplay changes are checked in play mode against the training dummy, using the game's console logs, which record every player combat state change, blade hit and hit result.
3. The developer reviews the change, makes sure they can explain how it works, and decides whether to keep it before it is committed to Git.
4. Separate AI reviews check correctness and quality, and the work is revised until neither finds a critical or important issue. This adds to steps 1 to 3 and does not replace them; the developer makes the final decision on what is committed.

Earlier work (the first three rows of the table) was checked only by the developer's own review and, for code, play testing.

**Example.** The AI correctness review of `HitCalculator` found that the blade's movement was not checked in the frame where an attack's active window opened or the frame where it closed, so a very short window could miss entirely. This was fixed, and play mode checks confirmed one hit per swing, before the code was committed.

### Limits and risks

- AI suggestions can be wrong while sounding confident, so nothing is accepted on the AI's word alone.
- AI-written code is harder to maintain if it is not understood, so each commit covers one feature, and only kept once the developer can explain them.

**To do before submission.** Confirm the module's rules on AI-assisted work with the supervisor and reference them here.
