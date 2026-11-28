using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using WinRT.Interop;

namespace FinderApp;

/// <summary>Systémové okno Zdieľať (Windows 11), rovnaké ako v Prieskumníkovi.</summary>
internal static class ShareHelper
{
    public static void Share(IntPtr hwnd, string path)
    {
        var manager = DataTransferManagerInterop.GetForWindow(hwnd);
        void OnRequested(DataTransferManager sender, DataRequestedEventArgs args)
        {
            sender.DataRequested -= OnRequested;
            var deferral = args.Request.GetDeferral();
            args.Request.Data.Properties.Title = System.IO.Path.GetFileName(path);
            _ = SetFileAsync();

            async Task SetFileAsync()
            {
                try
                {
                    var file = await StorageFile.GetFileFromPathAsync(path);
                    args.Request.Data.SetStorageItems(new IStorageItem[] { file });
                }
                catch (Exception ex)
                {
                    args.Request.FailWithDisplayText(ex.Message);
                }
                finally
                {
                    deferral.Complete();
                }
            }
        }
        manager.DataRequested += OnRequested;
        DataTransferManagerInterop.ShowShareUIForWindow(hwnd);
    }
}
