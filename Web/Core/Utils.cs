namespace ProgressionTracker.Web.Core;

internal class Utils
{
    public static IEnumerable<string> StringObjectIdValidation(string value)
    {
        if (!string.IsNullOrEmpty(value) && (value.Length != 24 || !IsHex(value)))
        {
            yield return "Invalid MongoID";
        }
    }

    public static IEnumerable<string> StringLengthValidation(string value)
    {
        if (!string.IsNullOrEmpty(value) && value.Length >= 19)
        {
            yield return "Invalid, Name too long";
        }
    }

    public static bool IsHex(IEnumerable<char> chars)
    {
        foreach (var c in chars)
        {
            var isHex = c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F';
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsHexAndValidLength(string value)
    {
        if (value.Length == 24 && IsHex(value))
        {
            return true;
        }
        return false;
    }

    public static bool IsStringAndValidLength(string value)
    {
        if (value.Length <= 19)
        {
            return true;
        }
        return false;
    }
}
