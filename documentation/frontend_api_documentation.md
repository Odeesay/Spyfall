# Spyfall Backend — Frontend Integration Guide

This document provides the complete API reference, real-time SignalR contracts, state lifecycle, and TypeScript definitions needed to build a web client for the **Spyfall** multiplayer game backend (.NET + SignalR + Microsoft Orleans).

---

## 1. Core Architecture & Concepts

### Server-Driven State & Anti-Cheat Projections
The game operates on a **Server-Driven State** model. The frontend does not calculate scores, assign roles, or manage phase transitions locally.
Whenever any state change occurs in a room, the server pushes a `RoomStateUpdated` SignalR event to each connected client with a **personalized `PlayerViewDto`**:
- **Civilians** receive `isSpy: false`, along with the actual `currentLocation` and their `roleInLocation`.
- **Spies** receive `isSpy: true`, while `currentLocation` and `roleInLocation` are strictly `null` (preventing inspection via browser DevTools).

### Player Identity & Reconnection Flow
SignalR assigns a new `ConnectionId` every time a page refreshes or a socket reconnects. Therefore, player identity is decoupled from the socket connection:
1. On first visit, the frontend must generate a persistent `playerId` (e.g., `crypto.randomUUID()`) and store it in `localStorage`.
2. When joining or creating a room, pass `(roomCode, playerId, playerName)` to `JoinRoom`.
3. **Page Refresh / Reconnect:** If a player refreshes the browser during an active round, read `playerId` from `localStorage` and invoke `JoinRoom` again with the same `roomCode` and `playerId`. The server will recognize the player, mark them as `isConnected: true`, and push their active role and round state.
4. **Room Cleanup:** If all players leave (`LeaveRoom`) or disconnect (`isConnected: false` for everyone), the active round is terminated and the room state is purged from server memory.

### Game Lifecycle (Phases)
```text
[Lobby] ──(StartRound)──► [Playing] ◄──(Vote "No" / Voting Timeout)──┐
   ▲                        │   │                                    │
   │                        │   └──(AccusePlayer: pauses timer)──► [Voting]
   │                        │                                        │
   │         (Round Timeout / SpyGuessLocation / EndRound)           │ (Unanimous "Yes")
   │                        ▼                                        ▼
   └──────(StartRound)─── [RoundOver] ◄──────────────────────────────┘
```

- **`Lobby`**: Players join up to `settings.maxPlayers`. Host can adjust `RoomSettings` (`roundDurationSeconds`, `votingDurationSeconds`, `spyCount`, `maxPlayers`, `accusationsPerPlayer`). To start a round, civilians must strictly outnumber spies (`players.length >= spyCount * 2 + 1` — so at least **3 players** for 1 spy, **5 players** for 2 spies, **7 players** for 3 spies). The first player to join becomes the Host (`isHost: true`). If the host leaves, host privileges transfer automatically to the next connected player.
- **`Playing`**: Main round countdown is active. Players ask each other questions in real life / voice chat. Each player can initiate accusations up to `settings.accusationsPerPlayer` times per round (tracked automatically by the server via `canAccuse`). The spy can guess the location at any time.
- **`Voting`**: Triggered when someone calls `AccusePlayer(suspectId)`. **The main round timer is paused.** The accuser's vote is automatically counted as `true` (Guilty). All other players *except the suspect* must vote:
  - A single `false` (Not Guilty) vote immediately cancels the vote and resumes `Playing` from the paused time.
  - If the voting timer expires without unanimity, the game resumes `Playing`.
  - If all required voters vote `true` (Guilty), the round ends (`RoundOver`).
- **`RoundOver`**: `lastRoundResult` is populated with the winner, reason, actual location, and spy IDs. Scores are updated (`+2` for winning Spies, `+1` for winning Civilians, `+0` if ended early by Host). The host can adjust `RoomSettings` or call `StartRound` to play again in the same room.

### Timer Synchronization
The server **does not** emit timer ticks every second. Instead, it sends reference timestamps:
- **Active countdown (`Playing` or `Voting`):** `phaseEndsAtUtc` is an ISO-8601 UTC string (e.g., `"2026-12-19T14:35:00.0000000+00:00"`). Compute remaining seconds locally via `setInterval`:
  ```ts
  const secondsLeft = Math.max(0, Math.ceil((Date.parse(view.phaseEndsAtUtc) - Date.now()) / 1000));
  ```
- **Paused round timer (during `Voting`):** While `phase === "Voting"`, `phaseEndsAtUtc` represents the voting deadline (`settings.votingDurationSeconds`), and `remainingRoundTimeMs` holds the frozen main round time in milliseconds (displayable as *"Round Paused — 05:42 left"*).

---

## 2. REST API Endpoints

- **Default Local Base URL:** `http://localhost:<PORT>` (`http://localhost:5000` in Docker, or check console output when running `Spyfall.Server` directly).
- **Content-Type:** `application/json` (all properties use `camelCase`; all enums are serialized as strings).
- **CORS:** Enabled with credentials support for local frontend development servers (Vite, Next.js, CRA, etc.).

### `GET /api/health`
Health check endpoint to verify backend availability.

**Response `200 OK`:**
```json
{
  "status": "Healthy"
}
```

---

### `POST /api/rooms`
Generates a random 4-character alphanumeric room code (excluding ambiguous characters like `0/O` and `1/I`).
*Note: Virtual actor rooms in Orleans activate automatically upon the first `JoinRoom` call, so calling this endpoint simply provides a clean random code for a "Create Room" button.*

**Response `200 OK`:**
```json
{
  "roomCode": "K7M2"
}
```

---

### `GET /api/rooms/settings`
Returns the default room configuration and validation boundaries (min/max limits) so the frontend can configure lobby sliders/inputs dynamically without hardcoding constraints.

**Response `200 OK`:**
```json
{
  "defaults": {
    "roundDurationSeconds": 480,
    "votingDurationSeconds": 30,
    "spyCount": 1,
    "maxPlayers": 8,
    "accusationsPerPlayer": 1
  },
  "limits": {
    "minRoundDurationSeconds": 60,
    "maxRoundDurationSeconds": 1200,
    "minVotingDurationSeconds": 10,
    "maxVotingDurationSeconds": 120,
    "minSpyCount": 1,
    "maxSpyCount": 3,
    "minPlayers": 3,
    "maxPlayers": 12,
    "minAccusationsPerPlayer": 1,
    "maxAccusationsPerPlayer": 3
  }
}
```

---

### `GET /api/locations`
Returns the full catalog of locations and the possible civilian roles within each location. Useful for rendering a reference sheet / location checklist grid in the UI.

**Response `200 OK`:**
```json
[
  {
    "name": "Submarine",
    "roles": [
      "Captain",
      "Cook",
      "Radio Operator",
      "Mechanic",
      "Navigator",
      "Sonar Technician"
    ]
  },
  {
    "name": "Hospital",
    "roles": [
      "Surgeon",
      "Nurse",
      "Patient",
      "Intern",
      "Anesthesiologist",
      "Security Guard"
    ]
  }
]
```

---

## 3. SignalR Hub Reference

- **Hub Endpoint:** `/hubs/spyfall`
- **Client Package:** `@microsoft/signalr` (`npm install @microsoft/signalr`)

### Server-to-Client Events (`connection.on`)

| Event Name | Payload Type | Description |
| :--- | :--- | :--- |
| `RoomStateUpdated` | `PlayerViewDto` | Fired whenever room state changes (player joins/leaves/disconnects, settings change, round starts, accusation starts, vote is cast, timer expires, or round ends). **Always subscribe to this event before invoking `JoinRoom`.** |

---

### Client-to-Server Methods (`connection.invoke`)

Most action methods return `RoomActionResult`:
```json
{
  "isSuccess": false,
  "errorMessage": "At least 5 players are required to start a round with 2 spies."
}
```
Always check `result.isSuccess`. If `false`, display `result.errorMessage` to the user (e.g., toast notification).

#### `JoinRoom(roomCode: string, playerId: string, playerName: string): Promise<RoomActionResult>`
Joins a room or reconnects an existing player.
- `roomCode`: Case-insensitive room code (automatically trimmed and uppercased by server).
- `playerId`: Persistent client-generated ID stored in `localStorage`.
- `playerName`: Display name (must not be empty/whitespace).
- **Rules:**
  - New players can join only during `Lobby` or `RoundOver`, and only if `players.length < settings.maxPlayers`.
  - Existing players in that room can call `JoinRoom` during any phase to reconnect.

#### `LeaveRoom(): Promise<void>`
Cleanly removes the current player from the room.
- If the leaving player is the Host, host status transfers to another connected player.
- If the last connected player leaves, the room is reset and deactivated.

#### `GetMyState(): Promise<PlayerViewDto | null>`
Fetches the caller's current `PlayerViewDto` on demand (returns `null` if the socket is not currently bound to a room). Useful when navigating between Lobby and Game routes in an SPA.

#### `UpdateSettings(settings: RoomSettings): Promise<RoomActionResult>`
Updates room configuration and broadcasts the new settings to everyone in the room via `RoomStateUpdated`.
- **Permissions:** Host only, during `Lobby` or `RoundOver`.
- **Validation Rules:**
  - All values must stay within the min/max bounds returned by `GET /api/rooms/settings`.
  - `maxPlayers` cannot be set lower than the current number of players already in the room.
  - `maxPlayers` must be at least `spyCount * 2 + 1` (e.g., setting `spyCount: 2` requires `maxPlayers >= 5`). *Note: the host CAN set `spyCount: 2` while alone in the lobby as long as `maxPlayers >= 5`.*

#### `StartRound(): Promise<RoomActionResult>`
Assigns location and roles, resets per-round accusation counters, and starts the main round timer (`Playing`).
- **Permissions:** Host only, during `Lobby` or `RoundOver`.
- **Validation Rules:** Requires `players.length >= settings.spyCount * 2 + 1` (minimum 3 players for 1 spy, 5 for 2 spies, 7 for 3 spies) so civilians always outnumber spies.

#### `EndRound(): Promise<RoomActionResult>`
Force-ends an active round early without awarding points (`winner: "None"`), revealing the location and spy(ies).
- **Permissions:** Host only, during `Playing` or `Voting`.

#### `AccusePlayer(suspectId: string): Promise<RoomActionResult>`
Pauses the main round timer and initiates a vote (`Voting`) against `suspectId`.
- **Permissions:** Any player during `Playing` who has `canAccuse === true`. A player cannot accuse themselves and can accuse up to `settings.accusationsPerPlayer` times per round.

#### `CastVote(isGuilty: boolean): Promise<RoomActionResult>`
Submits a vote during an active accusation (`true` = Guilty / convict suspect, `false` = Not Guilty / cancel vote and resume round).
- **Permissions:** All players **except `activeVoting.suspectId`** during `Voting`. (Note: `activeVoting.accuserId` has already voted `true` automatically).

#### `SpyGuessLocation(locationName: string): Promise<RoomActionResult>`
Allows a spy to reveal themselves and guess the current location (case-insensitive match against `possibleLocations`). Immediately transitions to `RoundOver`.
- **Permissions:** Spy only (`isSpy === true`), during `Playing` or `Voting`.

---

## 4. TypeScript Definitions (`spyfall.types.ts`)

Copy these interfaces directly into your frontend project:

```ts
export type GamePhase =
  | 'Lobby'
  | 'Playing'
  | 'Voting'
  | 'FinalVoting'
  | 'RoundOver';

export type RoundWinner = 'None' | 'Civilians' | 'Spy';

export interface RoomActionResult {
  isSuccess: boolean;
  errorMessage: string | null;
}

export interface RoomSettings {
  /** Default: 480 (8 minutes) | Range: 60..1200 */
  roundDurationSeconds: number;
  /** Default: 30 (30 seconds) | Range: 10..120 */
  votingDurationSeconds: number;
  /** Default: 1 | Range: 1..3 */
  spyCount: number;
  /** Default: 8 | Range: 3..12 (must be >= current players and >= spyCount * 2 + 1) */
  maxPlayers: number;
  /** Default: 1 | Range: 1..3 */
  accusationsPerPlayer: number;
}

export interface RoomSettingsLimits {
  minRoundDurationSeconds: number;
  maxRoundDurationSeconds: number;
  minVotingDurationSeconds: number;
  maxVotingDurationSeconds: number;
  minSpyCount: number;
  maxSpyCount: number;
  minPlayers: number;
  maxPlayers: number;
  minAccusationsPerPlayer: number;
  maxAccusationsPerPlayer: number;
}

export interface RoomSettingsMetadataDto {
  defaults: RoomSettings;
  limits: RoomSettingsLimits;
}

export interface LocationInfoDto {
  name: string;
  roles: string[];
}

export interface PlayerSummaryDto {
  playerId: string;
  name: string;
  isHost: boolean;
  isConnected: boolean;
  score: number;
  hasVoted: boolean;
}

export interface VotingStateDto {
  accuserId: string;
  suspectId: string;
  votesFor: number;
  votesAgainst: number;
  totalRequiredVotes: number;
}

export interface RoundResultDto {
  winner: RoundWinner;
  reason: string;
  actualLocation: string;
  spyIds: string[];
  spyGuessedLocation: string | null;
}

export interface PlayerViewDto {
  roomCode: string;
  phase: GamePhase;
  settings: RoomSettings;
  isSpy: boolean;
  /** Populated for civilians during Playing/Voting/RoundOver; null for spies and in Lobby */
  currentLocation: string | null;
  /** Populated for civilians during Playing/Voting/RoundOver; null for spies and in Lobby */
  roleInLocation: string | null;
  /** Full list of location names in the active pack (used by Spy to pick a guess & by Civilians as reference) */
  possibleLocations: string[];
  /** ISO-8601 UTC timestamp when the active timer (Playing or Voting) expires; null in Lobby/RoundOver */
  phaseEndsAtUtc: string | null;
  /** Remaining main round duration in ms while paused during Voting; null otherwise */
  remainingRoundTimeMs: number | null;
  /** Whether THIS player still has remaining accusations available in this round */
  canAccuse: boolean;
  /** Populated only when phase === 'Voting' */
  activeVoting: VotingStateDto | null;
  /** Populated when phase === 'RoundOver' */
  lastRoundResult: RoundResultDto | null;
  players: PlayerSummaryDto[];
}
```

---

## 5. Recommended UI Screens & Edge Cases Checklist

1. **Home / Join Screen:**
  - Input for `Player Name` (saved in `localStorage` for convenience).
  - **"Create Room"** button (`POST /api/rooms` → navigate to `/room/:code` → `joinRoom`) and **"Join Room"** input (`roomCode` → `joinRoom`).
2. **Lobby View (`phase === 'Lobby'`):**
  - Display shareable `roomCode` with a copy-to-clipboard button and occupancy counter (`${players.length} / ${settings.maxPlayers}`).
  - Player list showing `[HOST]` badge and `[OFFLINE]` indicator (`!isConnected`).
  - **Settings Form:** Fetch bounds once from `GET /api/rooms/settings`. Enable inputs/sliders only if current player has `isHost === true`; for non-host players, display `view.settings` as read-only badges/text. Call `UpdateSettings(newSettings)` on save or debounced change.
  - **"Start Game"** button for Host (disable in UI if `players.length < settings.spyCount * 2 + 1` and show a hint like *"Need at least 5 players for 2 spies"*).
3. **Active Game View (`phase === 'Playing' | 'Voting'`):**
  - Countdown timer driven by `phaseEndsAtUtc`.
  - **Role Card** (include a "Hide / Tap to Reveal" toggle so players sitting in the same physical room don't see each other's screens!).
  - **Accuse buttons** next to other players (shown/enabled only when `view.canAccuse === true` and `phase === 'Playing'`).
  - **Locations Reference Grid** (`possibleLocations` — allow players to cross out locations locally in UI state; if `view.isSpy === true`, add a **"Guess This Location"** action with confirmation modal).
  - **Voting Modal/Banner** when `phase === 'Voting'`: show who accused whom, current vote tally (`votesFor / totalRequiredVotes`), voting countdown (`settings.votingDurationSeconds`), and **Guilty / Not Guilty** buttons (hide buttons if current player is `suspectId` or already has `hasVoted === true` in `players`).
  - **"End Round"** button in header/menu for Host.
4. **Round Summary View (`phase === 'RoundOver'`):**
  - Highlight `lastRoundResult.winner`, `reason`, `actualLocation`, and reveal who the spy(ies) were (`spyIds`).
  - Updated scoreboard (`players` sorted by `score` descending).
  - Allow Host to tweak `RoomSettings` before the next round, **"Play Again"** button for Host (`StartRound`), and **"Leave Room"** button for everyone.