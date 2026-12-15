namespace Core.Domain;

public static class ArtworkViewport
{
    // Interseção de área positiva: bordas que apenas se tocam não estão visíveis.
    public static bool Intersects(double x,double y,double width,double height,double viewportWidth,double viewportHeight)
        => double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(width) && double.IsFinite(height) &&
           double.IsFinite(viewportWidth) && double.IsFinite(viewportHeight) &&
           width > 0 && height > 0 && viewportWidth > 0 && viewportHeight > 0 &&
           x < viewportWidth && y < viewportHeight && x + width > 0 && y + height > 0;
}
