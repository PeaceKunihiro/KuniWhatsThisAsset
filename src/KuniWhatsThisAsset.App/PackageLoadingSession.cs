using KuniWhatsThisAsset.Core;

namespace KuniWhatsThisAsset.App;
public partial class MainWindow
{
    private PackageSession? packageSession;
    private PackageReport? sessionReport;
    private void ClosePackageSession()
    {
        packageSession?.Dispose(); packageSession = null; sessionReport = null;
    }
    private PackageSession SessionFor(PackageReport source)
    {
        if(packageSession == null || !ReferenceEquals(sessionReport,source))
        {
            ClosePackageSession(); packageSession = new(source.SourcePath); sessionReport = source;
        }
        return packageSession;
    }
}
