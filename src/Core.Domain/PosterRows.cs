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

public sealed record PosterLayout(int Columns,double CardWidth,double CardHeight)
{
    public static PosterLayout Fit(double viewportWidth)
    {
        if (!double.IsFinite(viewportWidth) || viewportWidth <= 0) return new(1,128,192);
        double usable=Math.Max(1,viewportWidth-20);
        int columns=(int)Math.Clamp(Math.Floor(usable/180),1,50);
        // Use the whole row without exceeding the visual target; leave 12 DIP per card.
        double width=Math.Clamp(Math.Floor(usable/columns-12),1,200);
        return new(columns,width,Math.Round(width*1.5));
    }
}
