namespace FsrsSharp;

using System;
using System.Text.Json;

public class ReviewLog : IEquatable<ReviewLog>
{
    public long CardId { get; set; }
    public Rating Rating { get; set; }
    public DateTimeOffset ReviewDatetime { get; set; }
    public int? ReviewDuration { get; set; }

    public ReviewLog(long cardId, Rating rating, DateTimeOffset reviewDatetime, int? reviewDuration = null)
    {
        CardId = cardId;
        Rating = rating;
        ReviewDatetime = reviewDatetime;
        ReviewDuration = reviewDuration;
    }

    public string ToJson(JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions { WriteIndented = true };
        return JsonSerializer.Serialize(this, options);
    }

    public static ReviewLog FromJson(string json, JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<ReviewLog>(json, options) ?? throw new JsonException("Failed to deserialize ReviewLog");
    }

    public override string ToString() => ToJson();

    public bool Equals(ReviewLog? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return CardId == other.CardId
            && Rating == other.Rating
            && ReviewDatetime.Equals(other.ReviewDatetime)
            && ReviewDuration == other.ReviewDuration;
    }

    public override bool Equals(object? obj) => Equals(obj as ReviewLog);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 23 + CardId.GetHashCode();
            hash = hash * 23 + Rating.GetHashCode();
            hash = hash * 23 + ReviewDatetime.GetHashCode();
            hash = hash * 23 + (ReviewDuration?.GetHashCode() ?? 0);
            return hash;
        }
    }

    public static bool operator ==(ReviewLog? left, ReviewLog? right) => Equals(left, right);
    public static bool operator !=(ReviewLog? left, ReviewLog? right) => !Equals(left, right);
}
