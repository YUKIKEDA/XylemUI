using XylemUI;
using XylemUI.WebView;
using static XylemUI.Elements;

namespace WebViewSpike;

// The part variant with --drop (row WV1's first PR, design §5.0.6, "OS からのドロップ"), for a person to drop files from Explorer: the
// window's top is a box of XylemUI that takes dropped files and writes their names; below it, a page shown by Web.WebView writes the names
// of the files dropped on it, and a drop that the page does not take opens the file, as Edge does. The window stays open until closed.
internal static class DropCheck
{
    public const string Title = "WebViewSpike drop";

    private const string Html =
        "<!DOCTYPE html><html><head><title>drop page</title><style>html,body{margin:0;height:100%;background:#404040;color:#fff;"
        + "font:20px sans-serif}#zone{position:absolute;left:20px;top:20px;right:20px;height:160px;border:3px dashed #9cf;"
        + "display:flex;align-items:center;justify-content:center}#zone.over{background:#2a4a6a}#got{position:absolute;left:20px;"
        + "top:200px;right:20px}</style></head><body><div id=zone>頁: ここに落とす</div><div id=got>頁が受けた物: なし</div><script>"
        + "zone.ondragover=function(e){e.preventDefault();zone.className='over'};zone.ondragleave=function(){zone.className=''};"
        + "zone.ondrop=function(e){e.preventDefault();zone.className='';var n=[];for(var i=0;i<e.dataTransfer.files.length;i++)"
        + "n.push(e.dataTransfer.files[i].name);got.textContent='頁が受けた物: '+(n.length?n.join(', '):"
        + "'文字 '+e.dataTransfer.getData('text'))}</script></body></html>";

    public static Element Root()
    {
        var web = new WebViewController();
        web.NavigateToString(Html);
        Signal<string> dropped = Signal.Create("なし");
        return Column(
                Box(Text(() => "XylemUI の箱: ここに落とす。受けた物: " + dropped.Get()).Padding(12))
                    .Height(120)
                    .Background(Color.FromRgb(0x2B2B2B))
                    .DropTarget(
                        new DropTargetOptions<DroppedFiles>
                        {
                            Drop = (in DragEvent<DroppedFiles> e) => dropped.Set(string.Join(", ", e.Value.Paths.Select(Path.GetFileName))),
                        }
                    ),
                Web.WebView(web).Height(480)
            )
            .Width(800)
            .Height(600);
    }
}
