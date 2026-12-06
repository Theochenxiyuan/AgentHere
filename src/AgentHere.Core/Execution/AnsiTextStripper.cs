using System.Text;

namespace AgentHere.Core.Execution;

/// <summary>
/// Removes ANSI / VT escape sequences from CLI output and applies carriage-return line overwrites.
/// Chunks can be appended as they arrive: escape sequences and CRLF pairs split across chunks are handled.
/// </summary>
public sealed class AnsiTextStripper
{
    private const char Escape = '\u001B';
    private const char StringTerminator = '\u009C';

    private enum State
    {
        Text,
        Escape,
        EscapeIntermediate,
        Csi,
        Osc,
        OscEscape,
        ControlString,
        ControlStringEscape,
    }

    private readonly StringBuilder _output = new();
    private readonly int _maxLength;
    private State _state;
    private bool _pendingCarriageReturn;
    private int _lineStart;

    public AnsiTextStripper(int maxLength = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);
        _maxLength = maxLength;
    }

    /// <summary>True once text was dropped because the capture limit was reached.</summary>
    public bool IsTruncated { get; private set; }

    public int Length => _output.Length;

    public string Text => _output.ToString();

    public static string Strip(string? input)
    {
        var stripper = new AnsiTextStripper();
        stripper.Append(input);
        return stripper.Text;
    }

    public void Append(string? chunk) => Append(chunk.AsSpan());

    public void Append(ReadOnlySpan<char> chunk)
    {
        foreach (var c in chunk)
        {
            Process(c);
        }
    }

    /// <summary>Returns up to the last <paramref name="maxChars"/> characters of the cleaned text.</summary>
    public string GetTail(int maxChars)
    {
        var length = Math.Min(Math.Max(0, maxChars), _output.Length);
        return length == 0 ? string.Empty : _output.ToString(_output.Length - length, length);
    }

    public bool HasVisibleText()
    {
        foreach (var chunk in _output.GetChunks())
        {
            foreach (var c in chunk.Span)
            {
                if (!char.IsWhiteSpace(c))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void Process(char c)
    {
        switch (_state)
        {
            case State.Text:
                ProcessText(c);
                return;

            case State.Escape:
                _state = c switch
                {
                    '[' => State.Csi,
                    ']' => State.Osc,
                    'P' or 'X' or '^' or '_' => State.ControlString,
                    >= '\u0020' and <= '\u002F' => State.EscapeIntermediate,
                    Escape => State.Escape,
                    // Two-character sequences such as ESC 7 / ESC M end here; the final character is dropped.
                    _ => State.Text,
                };
                return;

            case State.EscapeIntermediate:
                if (c is < '\u0020' or > '\u002F')
                {
                    _state = State.Text;
                }

                return;

            case State.Csi:
                if (c is >= '\u0040' and <= '\u007E')
                {
                    _state = State.Text;
                }
                else if (c == Escape)
                {
                    _state = State.Escape;
                }

                return;

            case State.Osc:
                if (c is '\a' or StringTerminator)
                {
                    _state = State.Text;
                }
                else if (c == Escape)
                {
                    _state = State.OscEscape;
                }

                return;

            case State.ControlString:
                if (c == StringTerminator)
                {
                    _state = State.Text;
                }
                else if (c == Escape)
                {
                    _state = State.ControlStringEscape;
                }

                return;

            case State.OscEscape:
            case State.ControlStringEscape:
                if (c == '\\')
                {
                    _state = State.Text;
                }
                else
                {
                    // ESC without the string terminator aborts the string and starts a new sequence.
                    _state = State.Escape;
                    Process(c);
                }

                return;
        }
    }

    private void ProcessText(char c)
    {
        switch (c)
        {
            case Escape:
                _state = State.Escape;
                return;
            case '\u009B':
                _state = State.Csi;
                return;
            case '\u009D':
                _state = State.Osc;
                return;
            case '\u0090' or '\u0098' or '\u009E' or '\u009F':
                _state = State.ControlString;
                return;
            case '\r':
                _pendingCarriageReturn = true;
                return;
            case '\n':
                _pendingCarriageReturn = false;
                AppendChar('\n');
                _lineStart = _output.Length;
                return;
            case '\b':
                ApplyPendingCarriageReturn();
                if (!IsTruncated && _output.Length > _lineStart)
                {
                    _output.Length--;
                }

                return;
            case '\t':
                ApplyPendingCarriageReturn();
                AppendChar('\t');
                return;
        }

        if (char.IsControl(c))
        {
            return;
        }

        ApplyPendingCarriageReturn();
        AppendChar(c);
    }

    private void ApplyPendingCarriageReturn()
    {
        if (!_pendingCarriageReturn)
        {
            return;
        }

        _pendingCarriageReturn = false;
        if (!IsTruncated)
        {
            // A lone CR returns to the line start, so whatever follows replaces the current line (progress spinners).
            _output.Length = _lineStart;
        }
    }

    private void AppendChar(char c)
    {
        if (IsTruncated)
        {
            return;
        }

        if (_output.Length >= _maxLength)
        {
            IsTruncated = true;
            return;
        }

        _output.Append(c);
    }
}
