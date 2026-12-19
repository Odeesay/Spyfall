# Spyfall Backend

Backend for the multiplayer social deduction game **Spyfall**. 

This is `v1.0` — an initial working release. The core game loop, room management, round timers with pause, voting, and tests are implemented and ready for frontend integration. Game state currently lives in memory; database support and extra features will come later.

## Tech Stack

- C# / .NET
- Microsoft Orleans (actor model for stateful game rooms)
- ASP.NET Core SignalR (real-time WebSockets)
- xUnit (unit and integration tests)
- Docker & Docker Compose

## Running the Project

### With Docker

If you just want to run the backend (for example, to work on the frontend), you only need Docker Desktop installed:

```bash
docker compose up --build
```

The server will start on `http://localhost:5000`:
- Health check: `http://localhost:5000/api/health`
- Locations list: `http://localhost:5000/api/locations`
- SignalR Hub: `http://localhost:5000/hubs/spyfall`

To stop it:

```bash
docker compose down
```

### With .NET SDK

Start the server locally:

```bash
dotnet run --project src/Spyfall.Server
```

There is also a small CLI client in `tools/` to test gameplay locally without a browser. Open 3 terminal windows, run the command below, and join the same room code:

```bash
dotnet run --project tools/Spyfall.ConsoleClient
```

## Running Tests

```bash
dotnet test
```

## Frontend Docs

All REST endpoints, SignalR hub methods, timer logic, and TypeScript types are documented in [FRONTEND_API.md](./FRONTEND_API.md).
