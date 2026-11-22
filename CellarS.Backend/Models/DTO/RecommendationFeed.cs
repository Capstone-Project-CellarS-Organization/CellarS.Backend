namespace CellarS.Backend.Models.DTO;

public sealed record RecommendationItem(
    BookResponse Book,
    string Reason);

public sealed record RecommendationFeed(
    List<RecommendationItem> Recommended,
    List<BookResponse> Popular,
    List<BookResponse> Recent,
    bool Personalized);