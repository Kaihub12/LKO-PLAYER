using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Desktop.App;
using Infrastructure;

static partial class Program
{
    static void CheckDetailCoverOrder()
    {
        var card = new VodCard(new SeriesTitle("Controle de detalhes", "", 0, 0));
        var image = new Image();
        BitmapSource Bitmap(byte shade) => BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,
            new byte[]{shade,shade,shade,255},4);
        var automatic = Bitmap(32);
        var updated = Bitmap(240);

        MainWindow.TrySetAutomaticDetailCover(card,image,automatic);
        if (!ReferenceEquals(automatic,image.Source) || !ReferenceEquals(automatic,card.Artwork))
            throw new InvalidOperationException("Detalhes não aplicaram a primeira capa automática.");
        // A atualização manual terminou antes da carga automática iniciada na abertura.
        image.Source = card.Artwork = updated;
        MainWindow.TrySetAutomaticDetailCover(card,image,automatic);
        MainWindow.TrySetAutomaticDetailCover(card,image,null);
        if (!ReferenceEquals(updated,image.Source) || !ReferenceEquals(updated,card.Artwork))
            throw new InvalidOperationException("Uma resposta automática atrasada substituiu a capa atualizada.");
    }
}
