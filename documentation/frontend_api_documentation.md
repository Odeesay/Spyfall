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

- **`Lobby`**: Players join, host can adjust `RoomSettings`. Minimum **3 players** required to start. The first player to join becomes the Host (`isHost: true`). If the host leaves, host privileges transfer automatically to the next connected player.
- **`Playing`**: Main round countdown is active. Players ask each other questions in real life / voice chat. Each player can initiate an accusation **once per round** (`canAccuse: true`). The spy can guess the location at any time.
- **`Voting`**: Triggered when someone calls `AccusePlayer(suspectId)`. **The main round timer is paused.** The accuser's vote is automatically counted as `true` (Guilty). All other players *except the suspect* must vote:
  - A single `false` (Not Guilty) vote immediately cancels the vote and resumes `Playing` from the paused time.
  - If the voting timer expires without unanimity, the game resumes `Playing`.
  - If all required voters vote `true` (Guilty), the round ends (`RoundOver`).
- **`RoundOver`**: `lastRoundResult` is populated with the winner, reason, actual location, and spy IDs. Scores are updated (`+2` for a winning Spy, `+1` for winning Civilians, `+0` if ended early by Host). The host can call `StartRound` to play again in the same room.

### Timer Synchronization
The server **does not** emit timer ticks every second. Instead, it sends reference timestamps:
- **Active countdown (`Playing` or `Voting`):** `phaseEndsAtUtc` is an ISO-8601 UTC string (e.g., `"2026-12-19T14:35:00.0000000+00:00"`). Compute remaining seconds locally via `setInterval`:
  ```ts
  const secondsLeft = Math.max(0, Math.ceil((Date.parse(view.phaseEndsAtUtc) - Date.now()) / 1000));
  ```
- **Paused round timer (during `Voting`):** While `phase === "Voting"`, `phaseEndsAtUtc` represents the 30-second voting deadline, and `remainingRoundTimeMs` holds the frozen main round time in milliseconds (displayable as *"Round Paused — 05:42 left"*).

---

## 2. REST API Endpoints

- **Default Local Base URL:** `http://localhost:<PORT>` (check console output when running `Spyfall.Server`).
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
  "errorMessage": "The game requires at least 3 players."
}
```
Always check `result.isSuccess`. If `false`, display `result.errorMessage` to the user (e.g., toast notification).

#### `JoinRoom(roomCode: string, playerId: string, playerName: string): Promise<RoomActionResult>`
Joins a room or reconnects an existing player.
- `roomCode`: Case-insensitive room code (automatically trimmed and uppercased by server).
- `playerId`: Persistent client-generated ID stored in `localStorage`.
- `playerName`: Display name (must not be empty/whitespace).
- **Rules:** New players can join only during `Lobby` or `RoundOver`. Existing players in that room can call `JoinRoom` during any phase to reconnect.

#### `LeaveRoom(): Promise<void>`
Cleanly removes the current player from the room.
- If the leaving player is the Host, host status transfers to another connected player.
- If the last connected player leaves, the room is reset and deactivated.

#### `GetMyState(): Promise<PlayerViewDto | null>`
Fetches the caller's current `PlayerViewDto` on demand (returns `null` if the socket is not currently bound to a room). Useful when navigating between Lobby and Game routes in an SPA.

#### `UpdateSettings(settings: RoomSettings): Promise<RoomActionResult>`
Updates room configuration.
- **Permissions:** Host only, during `Lobby` or `RoundOver`.

#### `StartRound(): Promise<RoomActionResult>`
Assigns location and roles, resets per-round accusation flags, and starts the main round timer (`Playing`).
- **Permissions:** Host only, during `Lobby` or `RoundOver`. Requires at least **3 players** and `spyCount < players.length`.

#### `EndRound(): Promise<RoomActionResult>`
Force-ends an active round early without awarding points (`winner: "None"`), revealing the location and spy.
- **Permissions:** Host only, during `Playing` or `Voting`.

#### `AccusePlayer(suspectId: string): Promise<RoomActionResult>`
Pauses the main round timer and initiates a vote (`Voting`) against `suspectId`.
- **Permissions:** Any player during `Playing` who has `canAccuse === true`. A player cannot accuse themselves and can only accuse once per round.

#### `CastVote(isGuilty: boolean): Promise<RoomActionResult>`
Submits a vote during an active accusation (`true` = Guilty / convict suspect, `false` = Not Guilty / cancel vote and resume round).
- **Permissions:** All players **except `activeVoting.suspectId`** during `Voting`. (Note: `activeVoting.accuserId` has already voted `true` automatically).

#### `SpyGuessLocation(locationName: string): Promise<RoomActionResult>`
Allows the spy to reveal themselves and guess the current location (case-insensitive match against `possibleLocations`). Immediately transitions to `RoundOver`.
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
  /** Default: 480 (8 minutes) */
  roundDurationSeconds: number;
  /** Default: 30 (30 seconds) */
  votingDurationSeconds: number;
  /** Default: 1 */
  spyCount: number;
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
  /** Whether THIS player can currently trigger AccusePlayer */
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
   - Display shareable `roomCode` with a copy-to-clipboard button.
   - Player list showing `[HOST]` badge and `[OFFLINE]` indicator (`!isConnected`).
   - Settings form (enabled only if current player has `isHost === true`).
   - **"Start Game"** button for Host (disabled if `players.length < 3`).
3. **Active Game View (`phase === 'Playing' | 'Voting'`):**
   - Countdown timer driven by `phaseEndsAtUtc`.
   - **Role Card** (include a "Hide / Tap to Reveal" toggle so players sitting in the same physical room don't see each other's screens!).
   - **Accuse buttons** next to other players (shown/enabled only when `view.canAccuse === true` and `phase === 'Playing'`).
   - **Locations Reference Grid** (`possibleLocations` — allow players to cross out locations locally in UI state; if `view.isSpy === true`, add a **"Guess This Location"** action with confirmation modal).
   - **Voting Modal/Banner** when `phase === 'Voting'`: show who accused whom, current vote tally (`votesFor / totalRequiredVotes`), 30s voting countdown, and **Guilty / Not Guilty** buttons (hide buttons if current player is `suspectId` or already has `hasVoted === true` in `players`).
   - **"End Round"** button in header/menu for Host.
4. **Round Summary View (`phase === 'RoundOver'`):**
   - Highlight `lastRoundResult.winner`, `reason`, `actualLocation`, and reveal who the spy was (`spyIds`).
   - Updated scoreboard (`players` sorted by `score` descending).
   - **"Play Again"** button for Host (`StartRound`) and **"Leave Room"** button for everyone.