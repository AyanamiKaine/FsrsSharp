using Xunit;
using FsrsSharp;
using System;

namespace FsrsSharp.Tests;

public class FsrsSharpTests
{
    [Fact]
    public void Test_GetCardRetrievability_NewCard_ReturnsZero()
    {
        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();

        Assert.Equal(0.0, scheduler.GetCardRetrievability(card));
    }

    [Fact]
    public void Test_LearningSteps_Again_SchedulesOneMinute()
    {
        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var createdAt = card.Due;

        var (updated, _) = scheduler.ReviewCard(card, Rating.Again, card.Due);

        Assert.Equal(State.Learning, updated.State);
        Assert.Equal(0, updated.Step);

        var intervalSec = (updated.Due - createdAt).TotalSeconds;
        // expect approx 60 seconds
        Assert.InRange(intervalSec, 50, 70);
    }

    [Fact]
    public void Test_LearningSteps_Good_TwoSteps_GoesToReview()
    {
        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var createdAt = card.Due;

        var (c1, _) = scheduler.ReviewCard(card, Rating.Good, card.Due);
        Assert.Equal(State.Learning, c1.State);
        Assert.Equal(1, c1.Step);

        var (c2, _) = scheduler.ReviewCard(c1, Rating.Good, c1.Due);
        Assert.Equal(State.Review, c2.State);
        Assert.Null(c2.Step);

        var intervalHours = (c2.Due - createdAt).TotalHours;
        Assert.True(intervalHours >= 24);
    }

    [Fact]
    public void Test_ReviewCard_IvlHistory_MatchesExpected()
    {
        var ratings = new Rating[]
        {
            Rating.Good,
            Rating.Good,
            Rating.Good,
            Rating.Good,
            Rating.Good,
            Rating.Good,
            Rating.Again,
            Rating.Again,
            Rating.Good,
            Rating.Good,
            Rating.Good,
            Rating.Good,
            Rating.Good,
        };

        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var reviewDatetime = new DateTimeOffset(2022, 11, 29, 12, 30, 0, TimeSpan.Zero);

        var ivlHistory = new List<int>();
        foreach (var rating in ratings)
        {
            (card, _) = scheduler.ReviewCard(card, rating, reviewDatetime);
            var ivl = (card.Due - card.LastReview!.Value).Days;
            ivlHistory.Add(ivl);
            reviewDatetime = card.Due;
        }

        var expected = new int[] { 0, 2, 11, 46, 163, 498, 0, 0, 2, 4, 7, 12, 21 };
        Assert.Equal(expected, ivlHistory);
    }

    [Fact]
    public void Test_RepeatedCorrectReviews_DifficultyClampsToOne()
    {
        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();

        for (int i = 0; i < 10; i++)
        {
            var reviewDatetime = new DateTimeOffset(2022, 11, 29, 12, 30, 0, TimeSpan.Zero).AddMilliseconds(i);
            (card, _) = scheduler.ReviewCard(card, Rating.Easy, reviewDatetime);
        }

        Assert.NotNull(card.Difficulty);
        Assert.InRange(card.Difficulty.Value, 0.9999, 1.0001);
    }

    [Fact]
    public void Test_MemoState_StabilityAndDifficulty_Approx()
    {
        var scheduler = new Scheduler();
        var ratings = new Rating[] { Rating.Again, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good };
        var ivlHistory = new int[] { 0, 0, 1, 3, 8, 21 };

        var card = new Card();
        var reviewDatetime = new DateTimeOffset(2022, 11, 29, 12, 30, 0, TimeSpan.Zero);

        for (int i = 0; i < ratings.Length; i++)
        {
            reviewDatetime = reviewDatetime.AddDays(ivlHistory[i]);
            (card, _) = scheduler.ReviewCard(card, ratings[i], reviewDatetime);
        }

        Assert.NotNull(card.Stability);
        Assert.NotNull(card.Difficulty);
        Assert.InRange(card.Stability.Value, 53.62691 - 1e-4, 53.62691 + 1e-4);
        Assert.InRange(card.Difficulty.Value, 6.3574867 - 1e-4, 6.3574867 + 1e-4);
    }

    [Fact]
    public void Test_Fuzz_Deterministic_WithSeed()
    {
        // seed 1
        var scheduler = new Scheduler(enableFuzzing: true, randomSeed: 42);
        var card = new Card();
        (card, _) = scheduler.ReviewCard(card, Rating.Good, DateTimeOffset.UtcNow);
        (card, _) = scheduler.ReviewCard(card, Rating.Good, card.Due);
        var prevDue = card.Due;
        (card, _) = scheduler.ReviewCard(card, Rating.Good, card.Due);
        var interval = card.Due - prevDue;
        Assert.InRange(interval.Days, 9, 13);

        // seed 2
        var scheduler2 = new Scheduler(enableFuzzing: true, randomSeed: 12345);
        card = new Card();
        (card, _) = scheduler2.ReviewCard(card, Rating.Good, DateTimeOffset.UtcNow);
        (card, _) = scheduler2.ReviewCard(card, Rating.Good, card.Due);
        prevDue = card.Due;
        (card, _) = scheduler2.ReviewCard(card, Rating.Good, card.Due);
        interval = card.Due - prevDue;
        Assert.InRange(interval.Days, 9, 13);
    }

    [Fact]
    public void Test_Reschedule_SameScheduler()
    {
        var ratings = new Rating[]
        {
            Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good,
            Rating.Again, Rating.Again, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good
        };

        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var reviewLogs = new List<ReviewLog>();
        foreach (var rating in ratings)
        {
            (card, var reviewLog) = scheduler.ReviewCard(card, rating, card.Due);
            reviewLogs.Add(reviewLog);
        }

        var rescheduled = scheduler.RescheduleCard(card, reviewLogs);

        Assert.NotSame(card, rescheduled);
        Assert.Equal(card, rescheduled);
    }

    [Fact]
    public void Test_Reschedule_DifferentParameters()
    {
        var ratings = new Rating[]
        {
            Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good,
            Rating.Again, Rating.Again, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good
        };

        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var reviewLogs = new List<ReviewLog>();
        foreach (var rating in ratings)
        {
            (card, var reviewLog) = scheduler.ReviewCard(card, rating, card.Due);
            reviewLogs.Add(reviewLog);
        }

        var differentParameters = new double[]
        {
            0.12340357383516173,
            1.2931,
            2.397673571899466,
            8.2956,
            6.686820427099132,
            0.45021679958387956,
            3.077875127553957,
            0.053520395733247045,
            1.6539992229052127,
            0.1466206769107436,
            0.6300772488850335,
            1.611965002575047,
            0.012840136810798864,
            0.34853762746216305,
            1.8878958285806287,
            0.8546376191171063,
            1.8729,
            0.6748536823468675,
            0.20451266082721842,
            0.22622814695113844,
            0.46030603398979064,
        };

        var sched2 = new Scheduler(parameters: differentParameters, enableFuzzing: false);
        var rescheduled = sched2.RescheduleCard(card, reviewLogs);

        Assert.Equal(card.CardId, rescheduled.CardId);
        Assert.Equal(card.State, rescheduled.State);
        Assert.Equal(card.Step, rescheduled.Step);
        Assert.NotEqual(card.Stability, rescheduled.Stability);
        Assert.NotEqual(card.Difficulty, rescheduled.Difficulty);
        Assert.Equal(card.LastReview, rescheduled.LastReview);
        Assert.NotEqual(card.Due, rescheduled.Due);
    }

    [Fact]
    public void Test_Reschedule_DifferentDesiredRetention()
    {
        var ratings = new Rating[]
        {
            Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good,
            Rating.Again, Rating.Again, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good
        };

        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var reviewLogs = new List<ReviewLog>();
        foreach (var rating in ratings)
        {
            (card, var reviewLog) = scheduler.ReviewCard(card, rating, card.Due);
            reviewLogs.Add(reviewLog);
        }

        var sched2 = new Scheduler(desiredRetention: 0.8, enableFuzzing: false);
        var rescheduled = sched2.RescheduleCard(card, reviewLogs);

        Assert.Equal(card.CardId, rescheduled.CardId);
        Assert.Equal(card.State, rescheduled.State);
        Assert.Equal(card.Step, rescheduled.Step);
        Assert.Equal(card.Stability, rescheduled.Stability);
        Assert.Equal(card.Difficulty, rescheduled.Difficulty);
        Assert.Equal(card.LastReview, rescheduled.LastReview);
        Assert.True(card.Due < rescheduled.Due);
    }

    [Fact]
    public void Test_Reschedule_DifferentLearningSteps()
    {
        var ratings = new Rating[]
        {
            Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good,
            Rating.Again, Rating.Again, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good
        };

        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var reviewLogs = new List<ReviewLog>();
        foreach (var rating in ratings)
        {
            (card, var reviewLog) = scheduler.ReviewCard(card, rating, card.Due);
            reviewLogs.Add(reviewLog);
        }

        var differentLearning = Enumerable.Repeat(TimeSpan.FromMinutes(1), reviewLogs.Count).ToArray();
        var sched2 = new Scheduler(learningSteps: differentLearning, enableFuzzing: false);
        var rescheduled = sched2.RescheduleCard(card, reviewLogs);

        Assert.Equal(card.CardId, rescheduled.CardId);
        Assert.NotEqual(card.State, rescheduled.State);
        Assert.NotEqual(card.Step, rescheduled.Step);
        Assert.Equal(card.Stability, rescheduled.Stability);
        Assert.Equal(card.Difficulty, rescheduled.Difficulty);
        Assert.Equal(card.LastReview, rescheduled.LastReview);
        Assert.True(card.Due > rescheduled.Due);
    }

    [Fact]
    public void Test_Reschedule_WrongReviewLogs_Throws()
    {
        var ratings = new Rating[]
        {
            Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good,
            Rating.Again, Rating.Again, Rating.Good, Rating.Good, Rating.Good, Rating.Good, Rating.Good
        };

        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();
        var reviewLogs = new List<ReviewLog>();
        foreach (var rating in ratings)
        {
            (card, var reviewLog) = scheduler.ReviewCard(card, rating, card.Due);
            reviewLogs.Add(reviewLog);
        }

        var differentCardId = 123L;
        Assert.NotEqual(card.CardId, differentCardId);
        reviewLogs[0].CardId = differentCardId;

        Assert.Throws<ArgumentException>(() => scheduler.RescheduleCard(card, reviewLogs));
    }

    [Fact]
    public void Test_LearningCard_RateHard_OneLearningStep()
    {
        var firstLearningStep = TimeSpan.FromMinutes(10);
        var scheduler = new Scheduler(learningSteps: [firstLearningStep], enableFuzzing: false);

        var card = new Card();

        var initialDue = card.Due;

        (card, _) = scheduler.ReviewCard(card, Rating.Hard, card.Due);

        Assert.Equal(State.Learning, card.State);

        var newDue = card.Due;
        var interval = newDue - initialDue;

        var expected = TimeSpan.FromTicks((long)(firstLearningStep.Ticks * 1.5));
        var tolerance = TimeSpan.FromSeconds(1);

        Assert.InRange(Math.Abs((interval - expected).TotalSeconds), 0, tolerance.TotalSeconds);
    }

    [Fact]
    public void Test_LearningCard_RateHard_SecondLearningStep()
    {
        var first = TimeSpan.FromMinutes(1);
        var second = TimeSpan.FromMinutes(10);
        var scheduler = new Scheduler(learningSteps: [first, second], enableFuzzing: false);

        var card = new Card();

        Assert.Equal(State.Learning, card.State);
        Assert.Equal(0, card.Step);

        (card, _) = scheduler.ReviewCard(card, Rating.Good, card.Due);

        Assert.Equal(State.Learning, card.State);
        Assert.Equal(1, card.Step);

        var dueAfterFirst = card.Due;

        (card, _) = scheduler.ReviewCard(card, Rating.Hard, dueAfterFirst);

        var dueAfterSecond = card.Due;

        Assert.Equal(State.Learning, card.State);
        Assert.Equal(1, card.Step);

        var interval = dueAfterSecond - dueAfterFirst;
        var expected = second;
        var tolerance = TimeSpan.FromSeconds(1);

        Assert.InRange(Math.Abs((interval - expected).TotalSeconds), 0, tolerance.TotalSeconds);
    }

    [Fact]
    public void Test_LongTermStability_LearningState()
    {
        var scheduler = new Scheduler(enableFuzzing: false);
        var card = new Card();

        Assert.Equal(State.Learning, card.State);

        (card, _) = scheduler.ReviewCard(card, Rating.Easy, card.Due);
        Assert.Equal(State.Review, card.State);

        (card, _) = scheduler.ReviewCard(card, Rating.Again, card.Due);
        Assert.Equal(State.Relearning, card.State);

        var relearningDue = card.Due;
        var nextReviewOneDayLate = relearningDue.AddDays(1);

        (card, _) = scheduler.ReviewCard(card, Rating.Good, nextReviewOneDayLate);

        Assert.Equal(State.Review, card.State);
    }

    [Fact]
    public void Test_RelearningCard_RateHard_OneRelearningStep()
    {
        var first = TimeSpan.FromMinutes(10);
        var scheduler = new Scheduler(relearningSteps: [first], enableFuzzing: false);

        var card = new Card();

        // move to review
        (card, _) = scheduler.ReviewCard(card, Rating.Easy, card.Due);
        Assert.Equal(State.Review, card.State);

        // again -> relearning
        (card, _) = scheduler.ReviewCard(card, Rating.Again, card.Due);
        Assert.Equal(State.Relearning, card.State);
        Assert.Equal(0, card.Step);

        var prevDue = card.Due;
        (card, _) = scheduler.ReviewCard(card, Rating.Hard, prevDue);

        Assert.Equal(State.Relearning, card.State);
        Assert.Equal(0, card.Step);

        var newDue = card.Due;
        var interval = newDue - prevDue;
        var expected = TimeSpan.FromTicks((long)(first.Ticks * 1.5));
        var tolerance = TimeSpan.FromSeconds(1);

        Assert.InRange(Math.Abs((interval - expected).TotalSeconds), 0, tolerance.TotalSeconds);
    }

    [Fact]
    public void Test_RelearningCard_RateHard_TwoRelearningSteps()
    {
        var first = TimeSpan.FromMinutes(1);
        var second = TimeSpan.FromMinutes(10);
        var scheduler = new Scheduler(relearningSteps: [first, second], enableFuzzing: false);

        var card = new Card();

        (card, _) = scheduler.ReviewCard(card, Rating.Easy, card.Due);
        Assert.Equal(State.Review, card.State);

        (card, _) = scheduler.ReviewCard(card, Rating.Again, card.Due);
        Assert.Equal(State.Relearning, card.State);
        Assert.Equal(0, card.Step);

        var prevDue = card.Due;
        (card, _) = scheduler.ReviewCard(card, Rating.Hard, prevDue);

        Assert.Equal(State.Relearning, card.State);
        Assert.Equal(0, card.Step);

        var newDue = card.Due;
        var interval = newDue - prevDue;
        var expected = TimeSpan.FromTicks((first.Ticks + second.Ticks) / 2);
        var tolerance = TimeSpan.FromSeconds(1);

        Assert.InRange(Math.Abs((interval - expected).TotalSeconds), 0, tolerance.TotalSeconds);

        (card, _) = scheduler.ReviewCard(card, Rating.Good, card.Due);
        Assert.Equal(State.Relearning, card.State);
        Assert.Equal(1, card.Step);

        prevDue = card.Due;
        (card, _) = scheduler.ReviewCard(card, Rating.Hard, prevDue);
        newDue = card.Due;

        Assert.Equal(State.Relearning, card.State);
        Assert.Equal(1, card.Step);

        interval = newDue - prevDue;
        expected = second;
        Assert.InRange(Math.Abs((interval - expected).TotalSeconds), 0, tolerance.TotalSeconds);

        (card, _) = scheduler.ReviewCard(card, Rating.Easy, prevDue);
        Assert.Equal(State.Review, card.State);
        Assert.Null(card.Step);
    }
}

