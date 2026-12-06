namespace XylemUI.Desktop.Tests;

// Scratch probe of row B3's design PR: the native client's RangeValue SetValue on a named descendant.
internal sealed unsafe partial class UiaComClient
{
    /// <summary>Calls IUIAutomationRangeValuePattern::SetValue on the first descendant with a name.</summary>
    /// <param name="name">The descendant's name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The HRESULT of SetValue.</returns>
    public int SetRangeValueByName(string name, double value)
    {
        void* element = Find(30005, name);
        try
        {
            Guid iid = new("59213f4f-7346-49e5-b120-80555987a148");
            void* pattern;
            Check(((delegate* unmanaged<void*, int, Guid*, void**, int>)Slot(element, 14))(element, 10003, &iid, &pattern));
            try
            {
                return ((delegate* unmanaged<void*, double, int>)Slot(pattern, 3))(pattern, value);
            }
            finally
            {
                Release(pattern);
            }
        }
        finally
        {
            Release(element);
        }
    }
}
