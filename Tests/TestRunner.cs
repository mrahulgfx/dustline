namespace Dustline.Tests;

internal sealed class TestRunner
{
    private int _passed;
    private int _failed;

    public void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failed++;
            Console.Error.WriteLine($"[FAIL] {name}: {exception.Message}");
        }
    }

    public int Summarize()
    {
        Console.WriteLine($"Test summary: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    public static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    public static void AssertNear(float actual, float expected, float tolerance, string label)
    {
        if (MathF.Abs(actual - expected) > tolerance)
        {
            throw new InvalidOperationException(
                $"{label}: expected {expected} +/- {tolerance}, got {actual}.");
        }
    }

    public static TException AssertThrows<TException>(Action action, string label)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException expected)
        {
            return expected;
        }
        catch (Exception unexpected)
        {
            throw new InvalidOperationException(
                $"{label}: expected {typeof(TException).Name}, got {unexpected.GetType().Name} ({unexpected.Message}).",
                unexpected);
        }

        throw new InvalidOperationException($"{label}: expected {typeof(TException).Name}, but no exception was thrown.");
    }
}
