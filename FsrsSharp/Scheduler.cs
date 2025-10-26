namespace FsrsSharp;


using System;
using System.Collections.Generic;
using System.Linq;

public class Scheduler
{
    // FSRS constants ported from the Python implementation
    private const double FSRS_DEFAULT_DECAY = 0.1542;

    private static readonly double[] DEFAULT_PARAMETERS =
    [
        0.212,
        1.2931,
        2.3065,
        8.2956,
        6.4133,
        0.8334,
        3.0194,
        0.001,
        1.8722,
        0.1666,
        0.796,
        1.4835,
        0.0614,
        0.2629,
        1.6483,
        0.6014,
        1.8729,
        0.5425,
        0.0912,
        0.0658,
        FSRS_DEFAULT_DECAY,
    ];

    private const double STABILITY_MIN = 0.001;

    private static readonly double[] LOWER_BOUNDS_PARAMETERS =
    [
        STABILITY_MIN,
        STABILITY_MIN,
        STABILITY_MIN,
        STABILITY_MIN,
        1.0,
        0.001,
        0.001,
        0.001,
        0.0,
        0.0,
        0.001,
        0.001,
        0.001,
        0.001,
        0.0,
        0.0,
        1.0,
        0.0,
        0.0,
        0.0,
        0.1,
    ];

    private const double INITIAL_STABILITY_MAX = 100.0;

    private static readonly double[] UPPER_BOUNDS_PARAMETERS =
    [
        INITIAL_STABILITY_MAX,
        INITIAL_STABILITY_MAX,
        INITIAL_STABILITY_MAX,
        INITIAL_STABILITY_MAX,
        10.0,
        4.0,
        4.0,
        0.75,
        4.5,
        0.8,
        3.5,
        5.0,
        0.25,
        0.9,
        4.0,
        1.0,
        6.0,
        2.0,
        2.0,
        0.8,
        0.8,
    ];

    private const double MIN_DIFFICULTY = 1.0;
    private const double MAX_DIFFICULTY = 10.0;

    private record FuzzRange(double Start, double End, double Factor);

    private static readonly FuzzRange[] FUZZ_RANGES =
    [
        new FuzzRange(2.5, 7.0, 0.15),
        new FuzzRange(7.0, 20.0, 0.1),
        new FuzzRange(20.0, double.PositiveInfinity, 0.05),
    ];

    public IReadOnlyList<double> Parameters { get; }
    public double DesiredRetention { get; set; }
    public TimeSpan[] LearningSteps { get; set; }
    public TimeSpan[] RelearningSteps { get; set; }
    public int MaximumInterval { get; set; }
    public bool EnableFuzzing { get; set; }

    private readonly double _DECAY;
    private readonly double _FACTOR;
    private readonly Random _random;

    public Scheduler(
        IEnumerable<double>? parameters = null,
        double desiredRetention = 0.9,
        TimeSpan[]? learningSteps = null,
        TimeSpan[]? relearningSteps = null,
        int maximumInterval = 36500,
        bool enableFuzzing = true,
        int? randomSeed = null)
    {
        var paramList = parameters != null ? parameters.ToArray() : DEFAULT_PARAMETERS;
        ValidateParameters(paramList);

        Parameters = Array.AsReadOnly(paramList);
        DesiredRetention = desiredRetention;
        LearningSteps = learningSteps ?? [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10)];
        RelearningSteps = relearningSteps ?? [TimeSpan.FromMinutes(10)];
        MaximumInterval = maximumInterval;
        EnableFuzzing = enableFuzzing;

        _DECAY = -Parameters[20];
        _FACTOR = Math.Pow(0.9, 1.0 / _DECAY) - 1.0;

        _random = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
    }

    private static void ValidateParameters(double[] parameters)
    {
        if (parameters.Length != LOWER_BOUNDS_PARAMETERS.Length)
        {
            throw new ArgumentException($"Expected {LOWER_BOUNDS_PARAMETERS.Length} parameters, got {parameters.Length}.");
        }

        var errors = new List<string>();
        for (int i = 0; i < parameters.Length; i++)
        {
            var p = parameters[i];
            if (!(LOWER_BOUNDS_PARAMETERS[i] <= p && p <= UPPER_BOUNDS_PARAMETERS[i]))
            {
                errors.Add($"parameters[{i}] = {p} is out of bounds: ({LOWER_BOUNDS_PARAMETERS[i]}, {UPPER_BOUNDS_PARAMETERS[i]})");
            }
        }

        if (errors.Count > 0)
        {
            throw new ArgumentException("One or more parameters are out of bounds:\n" + string.Join('\n', errors));
        }
    }

    public double GetCardRetrievability(Card card, DateTimeOffset? currentDatetime = null)
    {
        if (card.LastReview == null)
            return 0.0;

        if (card.Stability == null)
            return 0.0;

        var now = currentDatetime ?? DateTimeOffset.UtcNow;
        var elapsedDays = Math.Max(0, (int)(now - card.LastReview.Value).TotalDays);

        // (1 + FACTOR * elapsed_days / stability) ** DECAY
        var baseValue = 1.0 + _FACTOR * elapsedDays / card.Stability.Value;
        return Math.Pow(baseValue, _DECAY);
    }

    private static double ClampDifficulty(double difficulty)
    {
        return Math.Min(Math.Max(difficulty, MIN_DIFFICULTY), MAX_DIFFICULTY);
    }

    private static double ClampStability(double stability)
    {
        return Math.Max(stability, STABILITY_MIN);
    }

    private double InitialStability(Rating rating)
    {
        var idx = (int)rating - 1;
        var initial = Parameters[idx];
        return ClampStability(initial);
    }

    private double InitialDifficulty(Rating rating, bool clamp)
    {
        var r = (int)rating - 1;
        var initial = Parameters[4] - Math.Exp(Parameters[5] * r) + 1.0;
        return clamp ? ClampDifficulty(initial) : initial;
    }

    private int NextInterval(double stability)
    {
        var nextInterval = stability / _FACTOR * (Math.Pow(DesiredRetention, 1.0 / _DECAY) - 1.0);
        var rounded = (int)Math.Round(nextInterval);
        rounded = Math.Max(rounded, 1);
        rounded = Math.Min(rounded, MaximumInterval);
        return rounded;
    }

    private double ShortTermStability(double stability, Rating rating)
    {
        var r = (int)rating;
        var increase = Math.Exp(Parameters[17] * (r - 3 + Parameters[18])) * Math.Pow(stability, -Parameters[19]);

        if (rating == Rating.Good || rating == Rating.Easy)
            increase = Math.Max(increase, 1.0);

        var shortTerm = stability * increase;
        return ClampStability(shortTerm);
    }

    private double NextDifficulty(double difficulty, Rating rating)
    {
        double LinearDamping(double deltaDifficulty, double diff) => (10.0 - diff) * deltaDifficulty / 9.0;
        double MeanReversion(double arg1, double arg2) => Parameters[7] * arg1 + (1.0 - Parameters[7]) * arg2;

        var arg1 = InitialDifficulty(Rating.Easy, clamp: false);
        var deltaDifficulty = -(Parameters[6] * (((int)rating) - 3));
        var arg2 = difficulty + LinearDamping(deltaDifficulty, difficulty);

        var next = MeanReversion(arg1, arg2);
        next = ClampDifficulty(next);
        return next;
    }

    private double NextForgetStability(double difficulty, double stability, double retrievability)
    {
        var p = Parameters;
        var longTerm = p[11] * Math.Pow(difficulty, -p[12]) * (Math.Pow(stability + 1.0, p[13]) - 1.0) * Math.Exp((1.0 - retrievability) * p[14]);
        var shortTerm = stability / Math.Exp(p[17] * p[18]);
        return Math.Min(longTerm, shortTerm);
    }

    private double NextRecallStability(double difficulty, double stability, double retrievability, Rating rating)
    {
        var hardPenalty = rating == Rating.Hard ? Parameters[15] : 1.0;
        var easyBonus = rating == Rating.Easy ? Parameters[16] : 1.0;

        return stability * (1.0 + Math.Exp(Parameters[8]) * (11.0 - difficulty) * Math.Pow(stability, -Parameters[9]) * (Math.Exp((1.0 - retrievability) * Parameters[10]) - 1.0) * hardPenalty * easyBonus);
    }

    private double NextStability(double difficulty, double stability, double retrievability, Rating rating)
    {
        double next;
        if (rating == Rating.Again)
        {
            next = NextForgetStability(difficulty, stability, retrievability);
        }
        else
        {
            next = NextRecallStability(difficulty, stability, retrievability, rating);
        }
        return ClampStability(next);
    }

    private TimeSpan GetFuzzedInterval(TimeSpan interval)
    {
        var days = interval.Days;
        if (days < 2.5)
            return interval;

        double delta = 1.0;
        foreach (var fr in FUZZ_RANGES)
        {
            var overlap = Math.Max(Math.Min(days, fr.End) - fr.Start, 0.0);
            delta += fr.Factor * overlap;
        }

        var minIvl = (int)Math.Round(days - delta);
        var maxIvl = (int)Math.Round(days + delta);

        minIvl = Math.Max(2, minIvl);
        maxIvl = Math.Min(maxIvl, MaximumInterval);
        minIvl = Math.Min(minIvl, maxIvl);

        var fuzzed = _random.NextDouble() * (maxIvl - minIvl + 1) + minIvl;
        var fuzzedRounded = Math.Min((int)Math.Round(fuzzed), MaximumInterval);
        return TimeSpan.FromDays(fuzzedRounded);
    }

    public (Card, ReviewLog) ReviewCard(Card card, Rating rating, DateTimeOffset? reviewDatetime = null, int? reviewDuration = null)
    {
        if (reviewDatetime.HasValue && reviewDatetime.Value.Offset != TimeSpan.Zero)
            throw new ArgumentException("datetime must be timezone-aware and set to UTC", nameof(reviewDatetime));

        // copy card
        var c = new Card(card.CardId, card.State, card.Step, card.Stability, card.Difficulty, card.Due, card.LastReview);

        var now = reviewDatetime ?? DateTimeOffset.UtcNow;

        int? daysSinceLastReview = c.LastReview.HasValue ? (int?)(now - c.LastReview.Value).TotalDays : null;

        switch (c.State)
        {
            case State.Learning:
                if (c.Step == null) throw new InvalidOperationException("Learning card must have a step");

                // update stability and difficulty
                if (c.Stability == null || c.Difficulty == null)
                {
                    c.Stability = InitialStability(rating);
                    c.Difficulty = InitialDifficulty(rating, clamp: true);
                }
                else if (daysSinceLastReview.HasValue && daysSinceLastReview.Value < 1)
                {
                    c.Stability = ShortTermStability(c.Stability.Value, rating);
                    c.Difficulty = NextDifficulty(c.Difficulty.Value, rating);
                }
                else
                {
                    var retr = GetCardRetrievability(c, now);
                    c.Stability = NextStability(c.Difficulty.Value, c.Stability.Value, retr, rating);
                    c.Difficulty = NextDifficulty(c.Difficulty.Value, rating);
                }

                TimeSpan nextInterval;
                if (LearningSteps.Length == 0 || (c.Step >= LearningSteps.Length && (rating == Rating.Hard || rating == Rating.Good || rating == Rating.Easy)))
                {
                    c.State = State.Review;
                    c.Step = null;
                    var nextDays = NextInterval(c.Stability.Value);
                    nextInterval = TimeSpan.FromDays(nextDays);
                }
                else
                {
                    switch (rating)
                    {
                        case Rating.Again:
                            c.Step = 0;
                            nextInterval = LearningSteps[c.Step.Value];
                            break;
                        case Rating.Hard:
                            if (c.Step == 0 && LearningSteps.Length == 1)
                                nextInterval = TimeSpan.FromTicks((long)(LearningSteps[0].Ticks * 1.5));
                            else if (c.Step == 0 && LearningSteps.Length >= 2)
                                nextInterval = TimeSpan.FromTicks((LearningSteps[0].Ticks + LearningSteps[1].Ticks) / 2);
                            else
                                nextInterval = LearningSteps[c.Step.Value];
                            break;
                        case Rating.Good:
                            if (c.Step.Value + 1 == LearningSteps.Length)
                            {
                                c.State = State.Review;
                                c.Step = null;
                                var nextDays = NextInterval(c.Stability.Value);
                                nextInterval = TimeSpan.FromDays(nextDays);
                            }
                            else
                            {
                                c.Step = c.Step + 1;
                                nextInterval = LearningSteps[c.Step.Value];
                            }
                            break;
                        case Rating.Easy:
                            c.State = State.Review;
                            c.Step = null;
                            var nd = NextInterval(c.Stability.Value);
                            nextInterval = TimeSpan.FromDays(nd);
                            break;
                        default:
                            throw new InvalidOperationException("Unknown rating");
                    }
                }

                if (EnableFuzzing && c.State == State.Review)
                    nextInterval = GetFuzzedInterval(nextInterval);

                c.Due = now + nextInterval;
                c.LastReview = now;

                var reviewLog = new ReviewLog(c.CardId, rating, now, reviewDuration);
                return (c, reviewLog);

            case State.Review:
                if (c.Stability == null || c.Difficulty == null) throw new InvalidOperationException("Review card must have stability and difficulty");

                if (daysSinceLastReview.HasValue && daysSinceLastReview.Value < 1)
                {
                    c.Stability = ShortTermStability(c.Stability.Value, rating);
                }
                else
                {
                    var retr = GetCardRetrievability(c, now);
                    c.Stability = NextStability(c.Difficulty.Value, c.Stability.Value, retr, rating);
                }

                c.Difficulty = NextDifficulty(c.Difficulty.Value, rating);

                TimeSpan nextIntervalRev;
                if (rating == Rating.Again)
                {
                    if (RelearningSteps.Length == 0)
                    {
                        var nextDays = NextInterval(c.Stability.Value);
                        nextIntervalRev = TimeSpan.FromDays(nextDays);
                    }
                    else
                    {
                        c.State = State.Relearning;
                        c.Step = 0;
                        nextIntervalRev = RelearningSteps[c.Step.Value];
                    }
                }
                else
                {
                    var nextDays = NextInterval(c.Stability.Value);
                    nextIntervalRev = TimeSpan.FromDays(nextDays);
                }

                if (EnableFuzzing && c.State == State.Review)
                    nextIntervalRev = GetFuzzedInterval(nextIntervalRev);

                c.Due = now + nextIntervalRev;
                c.LastReview = now;

                var reviewLogRev = new ReviewLog(c.CardId, rating, now, reviewDuration);
                return (c, reviewLogRev);

            case State.Relearning:
                if (c.Stability == null || c.Difficulty == null || c.Step == null) throw new InvalidOperationException("Relearning card must have stability, difficulty and step");

                if (daysSinceLastReview.HasValue && daysSinceLastReview.Value < 1)
                {
                    c.Stability = ShortTermStability(c.Stability.Value, rating);
                    c.Difficulty = NextDifficulty(c.Difficulty.Value, rating);
                }
                else
                {
                    var retr = GetCardRetrievability(c, now);
                    c.Stability = NextStability(c.Difficulty.Value, c.Stability.Value, retr, rating);
                    c.Difficulty = NextDifficulty(c.Difficulty.Value, rating);
                }

                TimeSpan nextIntervalRel;
                if (RelearningSteps.Length == 0 || (c.Step >= RelearningSteps.Length && (rating == Rating.Hard || rating == Rating.Good || rating == Rating.Easy)))
                {
                    c.State = State.Review;
                    c.Step = null;
                    var nextDays = NextInterval(c.Stability.Value);
                    nextIntervalRel = TimeSpan.FromDays(nextDays);
                }
                else
                {
                    switch (rating)
                    {
                        case Rating.Again:
                            c.Step = 0;
                            nextIntervalRel = RelearningSteps[c.Step.Value];
                            break;
                        case Rating.Hard:
                            if (c.Step == 0 && RelearningSteps.Length == 1)
                                nextIntervalRel = TimeSpan.FromTicks((long)(RelearningSteps[0].Ticks * 1.5));
                            else if (c.Step == 0 && RelearningSteps.Length >= 2)
                                nextIntervalRel = TimeSpan.FromTicks((RelearningSteps[0].Ticks + RelearningSteps[1].Ticks) / 2);
                            else
                                nextIntervalRel = RelearningSteps[c.Step.Value];
                            break;
                        case Rating.Good:
                            if (c.Step.Value + 1 == RelearningSteps.Length)
                            {
                                c.State = State.Review;
                                c.Step = null;
                                var nextDays = NextInterval(c.Stability.Value);
                                nextIntervalRel = TimeSpan.FromDays(nextDays);
                            }
                            else
                            {
                                c.Step = c.Step + 1;
                                nextIntervalRel = RelearningSteps[c.Step.Value];
                            }
                            break;
                        case Rating.Easy:
                            c.State = State.Review;
                            c.Step = null;
                            var nd2 = NextInterval(c.Stability.Value);
                            nextIntervalRel = TimeSpan.FromDays(nd2);
                            break;
                        default:
                            throw new InvalidOperationException("Unknown rating");
                    }
                }

                if (EnableFuzzing && c.State == State.Review)
                    nextIntervalRel = GetFuzzedInterval(nextIntervalRel);

                c.Due = now + nextIntervalRel;
                c.LastReview = now;

                var reviewLogRel = new ReviewLog(c.CardId, rating, now, reviewDuration);
                return (c, reviewLogRel);

            default:
                throw new InvalidOperationException("Unknown card state");
        }
    }

    public Card RescheduleCard(Card card, IReadOnlyList<ReviewLog> reviewLogs)
    {
        foreach (var log in reviewLogs)
        {
            if (log.CardId != card.CardId)
                throw new ArgumentException($"ReviewLog card_id {log.CardId} does not match Card card_id {card.CardId}");
        }

        var sorted = reviewLogs.OrderBy(l => l.ReviewDatetime).ToList();

        // Create a fresh card with the same card_id and due as in the Python implementation
        var rescheduled = new Card(card.CardId, due: card.Due);

        foreach (var log in sorted)
        {
            (rescheduled, _) = ReviewCard(rescheduled, log.Rating, log.ReviewDatetime, log.ReviewDuration);
        }

        return rescheduled;
    }
}
