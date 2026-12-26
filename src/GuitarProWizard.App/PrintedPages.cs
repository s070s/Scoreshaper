using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.App;

/// <summary>The pages of a <see cref="PrintJob"/> for the Windows printer: each page picture drawn on the chosen paper, made smaller when the page is larger (the margins are in the picture). This is the only printer-side code; the pages are made in Core.</summary>
public sealed class PrintedPages(PrintJob job, double paperWidth, double paperHeight)
{
    private const double DeviceUnitsPerPoint = 96.0 / 72.0;

    public DocumentPaginator DocumentPaginator { get; } = new PagePaginator(job, paperWidth, paperHeight);

    private sealed class PagePaginator(PrintJob job, double paperWidth, double paperHeight) : DocumentPaginator
    {
        public override bool IsPageCountValid => true;

        public override int PageCount => job.Pages.Count;

        public override Size PageSize { get; set; } = new(
            paperWidth > 0 ? paperWidth : job.PageWidth * DeviceUnitsPerPoint,
            paperHeight > 0 ? paperHeight : job.PageHeight * DeviceUnitsPerPoint);

        public override IDocumentPaginatorSource? Source => null;

        public override DocumentPage GetPage(int pageNumber)
        {
            var picture = Load(job.Pages[pageNumber].Picture);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                var (x, y, width, height) = PrintPageRange.PlaceOnPaper(job.PageWidth * DeviceUnitsPerPoint, job.PageHeight * DeviceUnitsPerPoint,
                    PageSize.Width, PageSize.Height);
                context.DrawImage(picture, new Rect(x, y, width, height));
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
