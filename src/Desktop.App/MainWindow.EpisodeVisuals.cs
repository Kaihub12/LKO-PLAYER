using Core.Domain;
using System.Windows;
using System.Windows.Controls;
using Infrastructure;

namespace Desktop.App;

public partial class MainWindow
{
    CancellationTokenSource? _selectedVisuals;

    void ClearSelectedVisuals()
    {
        _selectedVisuals?.Cancel(); _selectedVisuals=null;
        DetailBackdrop.Source=null;
        DetailThumbnail.Source=null;
        DetailThumbnail.Visibility=Visibility.Collapsed;
    }

    async Task LoadSelectedVisuals(DetailVisuals visuals,int seq,int episodeSeq)
    {
        using var cancel=new CancellationTokenSource();
        _selectedVisuals=cancel;
        var mode=_performance;
        async Task Load(Image target,string? address,string identity)
        {
            if (address is null) return;
            try
            {
                var bitmap=await Task.Run(()=>PosterLoader.LoadAsync(address,cancel.Token,identity,
                    mode.ArtworkMaxDimension,mode.AutomaticArtwork,priority:ArtworkPriority.Selected),cancel.Token);
                if (bitmap is null || cancel.IsCancellationRequested || !DetailCurrent(seq) || episodeSeq!=_episodeSeq) return;
                target.Source=bitmap;
                target.Visibility=Visibility.Visible;
            }
            catch (Exception) { /* Imagem opcional; não impedir a reprodução. */ }
        }
        try
        {
            await Task.WhenAll(Load(DetailBackdrop,visuals.Backdrop,visuals.BackdropIdentity),
                Load(DetailThumbnail,visuals.Thumbnail,visuals.ThumbnailIdentity));
        }
        finally { if (ReferenceEquals(_selectedVisuals,cancel)) _selectedVisuals=null; }
    }
}
