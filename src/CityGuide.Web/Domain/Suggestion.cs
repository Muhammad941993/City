using System.ComponentModel.DataAnnotations;

namespace CityGuide.Web.Domain;

/// <summary>
/// A visitor's idea for a new feature. Hidden from everyone but the admin until <see cref="IsPublic"/> is set,
/// after which it is one option in the public poll that visitors can vote for.
/// </summary>
public class Suggestion
{
    public const int MinLength = 5;
    public const int MaxLength = 300;

    public int Id { get; set; }

    [MaxLength(MaxLength)]
    public string Text { get; set; } = "";

    public bool IsPublic { get; set; }

    /// <summary>Concurrency token: two quick votes cannot overwrite each other's count (the second one retries).</summary>
    [ConcurrencyCheck]
    public int Votes { get; set; }

    public DateTime CreatedAt { get; set; }
}
