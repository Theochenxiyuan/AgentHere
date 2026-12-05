namespace AgentHere.Core.Execution;

/// <summary>Numbers pasted image and text capsules so labels stay short and freed numbers come back.</summary>
public static class PasteNumbering
{
    /// <summary>Returns the smallest positive number missing from <paramref name="usedNumbers"/>.</summary>
    public static int NextFree(IEnumerable<int> usedNumbers)
    {
        var used = usedNumbers.Where(n => n > 0).ToHashSet();
        var number = 1;
        while (used.Contains(number))
        {
            number++;
        }

        return number;
    }
}
