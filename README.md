# FsrsSharp

An idiomatic C# port of the Py-FSRS scheduler (Free Spaced Repetition Scheduler).

This repository contains a .NET implementation of the core FSRS scheduler ported from the Python project `py-fsrs`. It aims to keep the same behaviour and tests while adapting the API and design to be natural for C# developers.

Badges, licensing and the original Python project:

- Original project: https://github.com/open-spaced-repetition/py-fsrs
- License: MIT (see repository `LICENSE`)

## Supported platforms

- .NET 9.0 (the C# projects target `net9.0`)

## Quickstart

Create and use the scheduler in C#:

```csharp
using FsrsSharp;
using System;

var scheduler = new Scheduler();
var card = new Card();

// Rate the card (Rating.Again, Rating.Hard, Rating.Good, Rating.Easy)
(var updatedCard, var reviewLog) = scheduler.ReviewCard(card, Rating.Good);

Console.WriteLine($"Card due on: {updatedCard.Due}");
Console.WriteLine($"Review log: {reviewLog}");
```

Notes:

- New `Card` objects are due immediately upon creation.
- All datetimes used by the scheduler are UTC (`DateTimeOffset` with `Offset == TimeSpan.Zero`).

## API highlights

- `Scheduler` — main scheduler class. Key methods/properties:

  - `ReviewCard(Card card, Rating rating, DateTimeOffset? reviewDatetime = null, int? reviewDuration = null)` — returns `(Card updatedCard, ReviewLog reviewLog)`.
  - `GetCardRetrievability(Card card)` — returns a double probability in [0,1].
  - `RescheduleCard(Card card, IEnumerable<ReviewLog> reviewLogs)` — replay review logs to re-compute scheduling with a different scheduler configuration.
  - `ToJson()` / `FromJson()` helpers are available on scheduler-related classes where applicable.

- `Card` — represents the spaced repetition card. Important properties:

  - `CardId` (long) — unique id
  - `State` (`State` enum) — `Learning`, `Review`, or `Relearning`
  - `Step` (int?) — learning or relearning step index (nullable)
  - `Stability` (double?) and `Difficulty` (double?) — algorithmic state
  - `Due`, `LastReview` (DateTimeOffset?) — UTC datetimes
  - `ToJson()` / `FromJson()` helpers for serialization

- `ReviewLog` — record returned by `ReviewCard` containing the rating, timestamps and review duration. Implements equality and `ToString()`.

- `Rating` enum: `Again=1`, `Hard=2`, `Good=3`, `Easy=4`.
- `State` enum: `Learning=1`, `Review=2`, `Relearning=3`.

## Serialization

`Card`, `ReviewLog`, and `Scheduler` expose `ToJson()` and `FromJson()` / `ToDictionary()`-like helpers so you can persist scheduler state to a database or send across the wire.

Example:

```csharp
var json = card.ToJson();
var copy = Card.FromJson(json);
Debug.Assert(card == copy);
```

## Differences / Notes

- Fuzzing: the original Python implementation uses Python's RNG. The C# port uses `System.Random` (with optional seed) and tests make fuzzing deterministic by disabling fuzzing where precise parity is required or by seeding the RNG and relaxing exact equality checks.
- Optimizer: the Python project includes an optional optimizer. At the time of this port the optimizer is not fully ported to C#. `RescheduleCard` and scheduler parameter configuration exist and can be used to re-compute schedules after you provide optimized parameters.

## Contributing

Contributions and additional test ports are welcome. To add more parity with the Python project:

- Port remaining Python tests
- Add an optimizer port or interop layer if desired.

## License

This project inherits the repository's MIT license — see the top-level `LICENSE` file.
