# Automatic Timetable Generator

A web application that builds a clash-free weekly timetable for a university department. A coordinator enters the data, the system generates the timetable, and teachers and students see their own published schedule.

Built with **ASP.NET Core MVC (.NET 10)**, **Entity Framework Core**, **SQL Server**, **ASP.NET Core Identity** and **SignalR**.

## Features

- **Automatic generation** using backtracking with constraint checking
- **Three roles:** Coordinator, Teacher and Student
- **Setup data:** teachers, availability, courses, sections, rooms, working days, periods, breaks and assignments
- **Clear failure reports:** unplaced sessions are listed with reasons
- **Safe manual editing:** move, place, lock or remove a session, with every change checked
- **Versioned publishing:** published timetables are frozen copies, and old versions are kept
- **Live notification** to signed-in users when a timetable is published
- **Filter, print and CSV export**
- **Validation page** that runs six required test scenarios
- **Responsive layout** for desktop and phone

## Roles

| Role | Can do |
|---|---|
| Coordinator | Manage data and accounts, generate, edit, publish, view all |
| Teacher | View, print and export their own teaching schedule |
| Student | View, print and export their section's timetable |

There is no public registration. The coordinator creates all accounts.

## How the scheduling works

1. Every weekly session becomes one unit to place.
2. Units are sorted **hardest first**: labs, longer sessions, fewer suitable rooms, busier teachers.
3. For each unit, all legal day, period and room choices are listed.
4. Choices are ranked: avoid the same course twice a day, prefer lighter days, earlier times and the smallest suitable room.
5. If a later unit cannot be placed, the search **backtracks** and tries another choice.
6. The search stops when complete, when every option is tried, or at a limit (500,000 steps, or 10 seconds by default).

### Hard rules

- No teacher, section or room clash
- Room capacity and room type must fit
- Labs use consecutive periods in a lab room
- Breaks, working days and teacher availability are respected
- A teacher cannot exceed their limit of periods in a row

The generator, manual edits and publishing all use the same rule checker.

If the limit is reached, the system saves an incomplete draft and does **not** claim that no timetable exists. Incomplete drafts cannot be published.

## Architecture

```mermaid
flowchart TD
    B[Browser] --> C[Controllers]
    C --> S[Services]
    S --> E[Scheduling engine]
    S --> D[EF Core DbContext]
    D --> Q[(SQL Server)]
    S -. publish notice .-> H[SignalR hub]
    H -.-> B
```

The scheduling engine has no database or web code, so it can be tested on its own.

## Project structure

```text
Controllers/    Requests and permissions
Services/       Timetable logic, sample data, export
Scheduling/     Scheduler, rule checker, input analyzer
Data/           DbContext, seeding, shared queries
Models/         Database entities
ViewModels/     Data passed to the screens
Views/          Razor views
Hubs/           SignalR hub and notifier
Constants/      Role names
Migrations/     Code-first database migrations
wwwroot/        CSS, JavaScript, libraries
```

## Getting started

### Visual Studio

Requirements: Visual Studio with the ASP.NET workload, .NET 10 SDK and SQL Server.

1. Clone the repository and open the solution.
2. Check the connection string in `appsettings.json`.
3. Press **F5**. The database is created and updated on start.

### Docker

```bash
docker compose up --build
```

Open `http://localhost:8080`. Stop with `docker compose down`.

### Demo sign-in

| Email | Password |
|---|---|
| `hod@uni.edu` | `Hod@12345` |

This account is for local demonstration only. Change the seeded password, and set your own `SA_PASSWORD` for Docker, before any real use.

On an empty database, use **Load sample data** on the dashboard.

## Testing

xUnit tests cover clashes, capacity, availability, lab periods, search limits, random cases checked against a brute force solver, permissions, publishing and export.

```bash
dotnet test
```

GitHub Actions runs the tests on every push, then starts the containers and checks that the sign-in page responds.

## Limitations

- Designed for one department and a small dataset
- A very tight input may reach the search limit even if a solution exists
- Soft preferences are best effort, not guaranteed optimal
- Notifications reach only users who are connected
- No email password reset
