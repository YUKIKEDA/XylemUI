using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace NativeViews;

/// <summary>
/// A DirectComposition tree on a window: a desktop device with no rendering device (the WebView2 sample makes its device
/// with DCompositionCreateDevice2(nullptr, …), WebView2Samples@e0f1def5 SampleApps/WebView2APISample/AppWindow.cpp line
/// 1849), made with DCompositionCreateDevice3 so that its visuals are IDCompositionVisual3 (opacity, 3D transforms).
/// The target is topmost (TRUE), as XylemUI's Mica windows make theirs (src/XylemUI.Rendering.D3D11/D3D11Renderer.cs line 1481).
/// </summary>
internal sealed unsafe class Composition : IDisposable
{
    private IDCompositionTarget* _target;

    public Composition(HWND window)
    {
        IDCompositionDesktopDevice* device;
        Native.Check(DCompositionCreateDevice3(null, __uuidof<IDCompositionDesktopDevice>(), (void**)&device), "DCompositionCreateDevice3");
        Device = device;
        IDCompositionTarget* target;
        Native.Check(device->CreateTargetForHwnd(window, BOOL.TRUE, &target), "CreateTargetForHwnd");
        _target = target;
        Root = NewVisual();
        Native.Check(target->SetRoot((IDCompositionVisual*)Root), "SetRoot");
    }

    public IDCompositionDesktopDevice* Device { get; }

    public IDCompositionVisual3* Root { get; }

    public IDCompositionVisual3* NewVisual()
    {
        IDCompositionVisual2* visual;
        Native.Check(((IDCompositionDevice2*)Device)->CreateVisual(&visual), "CreateVisual");
        IDCompositionVisual3* visual3;
        Native.Check(visual->QueryInterface(__uuidof<IDCompositionVisual3>(), (void**)&visual3), "IDCompositionVisual3");
        visual->Release();
        return visual3;
    }

    /// <summary>
    /// Adds <paramref name="child"/> above the children <paramref name="parent"/> has: with no reference visual, insertAbove FALSE is
    /// above all siblings and TRUE below them (Microsoft Learn, IDCompositionVisual::AddVisual, remarks).
    /// </summary>
    public static void Add(IDCompositionVisual3* parent, IDCompositionVisual3* child) =>
        Native.Check(((IDCompositionVisual*)parent)->AddVisual((IDCompositionVisual*)child, BOOL.FALSE, null), "AddVisual");

    public static void Remove(IDCompositionVisual3* parent, IDCompositionVisual3* child) =>
        Native.Check(((IDCompositionVisual*)parent)->RemoveVisual((IDCompositionVisual*)child), "RemoveVisual");

    public static void SetContent(IDCompositionVisual3* visual, SwapChain? content) =>
        Native.Check(((IDCompositionVisual*)visual)->SetContent(content == null ? null : content.Content), "SetContent");

    public static void SetOffset(IDCompositionVisual3* visual, float x, float y)
    {
        Native.Check(((IDCompositionVisual*)visual)->SetOffsetX(x), "SetOffsetX");
        Native.Check(((IDCompositionVisual*)visual)->SetOffsetY(y), "SetOffsetY");
    }

    public static void SetOpacity(IDCompositionVisual3* visual, float opacity) => Native.Check(visual->SetOpacity(opacity), "SetOpacity");

    /// <summary>Sets a 2D transform (Matrix3x2 has the layout of D2D_MATRIX_3X2_F), or the identity.</summary>
    public static void SetTransform(IDCompositionVisual3* visual, Matrix3x2 matrix) =>
        Native.Check(((IDCompositionVisual*)visual)->SetTransform((D2D_MATRIX_3X2_F*)&matrix), "SetTransform");

    /// <summary>Clips a visual's subtree to a rectangle with the same radius at the four corners (IDCompositionRectangleClip).</summary>
    public void SetRoundedClip(IDCompositionVisual3* visual, float left, float top, float right, float bottom, float radius)
    {
        IDCompositionRectangleClip* clip;
        Native.Check(((IDCompositionDevice2*)Device)->CreateRectangleClip(&clip), "CreateRectangleClip");
        Native.Check(clip->SetLeft(left), "SetLeft");
        Native.Check(clip->SetTop(top), "SetTop");
        Native.Check(clip->SetRight(right), "SetRight");
        Native.Check(clip->SetBottom(bottom), "SetBottom");
        Native.Check(clip->SetTopLeftRadiusX(radius), "radius");
        Native.Check(clip->SetTopLeftRadiusY(radius), "radius");
        Native.Check(clip->SetTopRightRadiusX(radius), "radius");
        Native.Check(clip->SetTopRightRadiusY(radius), "radius");
        Native.Check(clip->SetBottomLeftRadiusX(radius), "radius");
        Native.Check(clip->SetBottomLeftRadiusY(radius), "radius");
        Native.Check(clip->SetBottomRightRadiusX(radius), "radius");
        Native.Check(clip->SetBottomRightRadiusY(radius), "radius");
        Native.Check(((IDCompositionVisual*)visual)->SetClip((IDCompositionClip*)clip), "SetClip");
        clip->Release();
    }

    public static void ClearClip(IDCompositionVisual3* visual) =>
        Native.Check(((IDCompositionVisual*)visual)->SetClip((IDCompositionClip*)null), "SetClip");

    /// <summary>Commits, as a frame does.</summary>
    public void CommitOnly() => Native.Check(((IDCompositionDevice2*)Device)->Commit(), "Commit");

    /// <summary>Commits and waits until DirectComposition has taken the batch.</summary>
    public void Commit()
    {
        Native.Check(((IDCompositionDevice2*)Device)->Commit(), "Commit");
        Native.Check(((IDCompositionDevice2*)Device)->WaitForCommitCompletion(), "WaitForCommitCompletion");
    }

    public void Dispose()
    {
        if (_target == null)
        {
            return;
        }

        _ = _target->SetRoot(null);
        Commit();
        _target->Release();
        _target = null;
        Root->Release();
        Device->Release();
    }
}
