namespace FsrsSharp;

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

public class Card : IEquatable<Card>
{
    public long CardId { get; set; }
    public State State { get; set; }
    public int? Step { get; set; }
    public double? Stability { get; set; }
    public double? Difficulty { get; set; }
    public DateTimeOffset Due { get; set; }
    public DateTimeOffset? LastReview { get; set; }

    public Card(
        long? cardId = null,
        State state = State.Learning,
        int? step = null,
        double? stability = null,
        double? difficulty = null,
        DateTimeOffset? due = null,
        DateTimeOffset? lastReview = null)
    {
        CardId = cardId ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        State = state;
        Step = state == State.Learning && step == null ? 0 : step;
        Stability = stability;
        Difficulty = difficulty;
        Due = due ?? DateTimeOffset.UtcNow;
        LastReview = lastReview;
    }

    public string ToJson(JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions { WriteIndented = true };
        return JsonSerializer.Serialize(this, options);
    }

    public static Card FromJson(string json, JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<Card>(json, options) ?? throw new JsonException("Failed to deserialize Card");
    }

    public override string ToString() => ToJson();

    public bool Equals(Card? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return CardId == other.CardId
            && State == other.State
            && Step == other.Step
            && NullableEquals(Stability, other.Stability)
            && NullableEquals(Difficulty, other.Difficulty)
            && Due.Equals(other.Due)
            && NullableEquals(LastReview, other.LastReview);
    }

    public override bool Equals(object? obj) => Equals(obj as Card);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 23 + CardId.GetHashCode();
            hash = hash * 23 + State.GetHashCode();
            hash = hash * 23 + (Step?.GetHashCode() ?? 0);
            hash = hash * 23 + (Stability?.GetHashCode() ?? 0);
            hash = hash * 23 + (Difficulty?.GetHashCode() ?? 0);
            hash = hash * 23 + Due.GetHashCode();
            hash = hash * 23 + (LastReview?.GetHashCode() ?? 0);
            return hash;
        }
    }

    public static bool operator ==(Card? left, Card? right) => Equals(left, right);
    public static bool operator !=(Card? left, Card? right) => !Equals(left, right);

    private static bool NullableEquals<T>(T? a, T? b) where T : struct
    {
        if (a.HasValue != b.HasValue) return false;
        if (!a.HasValue) return true;
        return EqualityComparer<T>.Default.Equals(a.GetValueOrDefault(), b.GetValueOrDefault());
    }
}
