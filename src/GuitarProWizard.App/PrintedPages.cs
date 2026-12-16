using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>The pages of a <see cref="PrintJob"/> for the Windows printer: each page picture drawn over the whole paper (the margins are in the picture). This is the only printer-side code; the pages are made in Core.</summary>
public sealed class PrintedPages(PrintJob job)
{
    private const double DeviceUnitsPerPoint = 96.0 / 72.0;

    public DocumentPaginator DocumentPaginator { get; } = new PagePaginator(job);

    private sealed class PagePaginator(PrintJob job) : DocumentPaginator
    {
        public override bool IsPageCountValid => true;

        public override int PageCount => job.Pages.Count;

        public override Size PageSize { get; set; } = new(job.PageWidth * DeviceUnitsPerPoint, job.PageHeight * DeviceUnitsPerPoint);

        public override IDocumentPaginatorSource? Source => null;

        public override DocumentPage GetPage(int pageNumber)
        {
            var picture = Load(job.Pages[pageNumber].Picture);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawImage(picture, new Rect(PageSize));
            }

            return new DocumentPage(visual, PageSize, new Rect(PageSize), new Rect(PageSize));
        }

        private static BitmapImage Load(byte[] picture)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(picture);
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
}
