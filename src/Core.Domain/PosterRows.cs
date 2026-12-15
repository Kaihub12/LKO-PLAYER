namespace Core.Domain;

// Um pôster de 168 DIP + margem de 12 DIP, reservando espaço para a barra vertical.
public static class PosterRows
{
    public static int Columns(double viewportWidth)
    {
        if (!double.IsFinite(viewportWidth) || viewportWidth <= 0) return 1;
        return (int)Math.Clamp(Math.Floor((viewportWidth - 20) / 180), 1, 50);
    }
}
