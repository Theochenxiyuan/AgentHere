using AgentHere.Core.Activation;

namespace AgentHere.Desktop.Shell;

internal static class ShellFolderViewReader
{
    /// <summary>
    /// Reads the selected items through the <c>Document</c> (IShellFolderViewDual) of a shell browser dispatch object.
    /// </summary>
    public static CapturedFileSelection? TryReadSelection(object browserObj)
    {
        object? documentObj = null;
        object? itemsObj = null;
        try
        {
            dynamic browser = browserObj;
            documentObj = browser.Document;
            if (documentObj is null)
            {
                return null;
            }

            dynamic document = documentObj;
            itemsObj = document.SelectedItems();
            if (itemsObj is null)
            {
                return null;
            }

            dynamic items = itemsObj;
            int totalCount = items.Count;
            if (totalCount <= 0)
            {
                return null;
            }

            var inspectCount = Math.Min(totalCount, HotkeyFileSelectionPolicy.MaximumInspectedItemCount);
            var paths = new List<string?>(inspectCount);
            for (var i = 0; i < inspectCount; i++)
            {
                object? itemObj = null;
                try
                {
                    itemObj = items.Item(i);
                    if (itemObj is null)
                    {
                        continue;
                    }

                    dynamic item = itemObj;
                    paths.Add(item.Path as string);
                }
                catch
                {
                }
                finally
                {
                    ShellComHelpers.ReleaseComObjectSafe(itemObj);
                }
            }

            return HotkeyFileSelectionPolicy.Select(paths, totalCount);
        }
        catch
        {
            return null;
        }
        finally
        {
            ShellComHelpers.ReleaseComObjectSafe(itemsObj);
            ShellComHelpers.ReleaseComObjectSafe(documentObj);
        }
    }
}
