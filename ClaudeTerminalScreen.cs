using System;
using System.Globalization;
using System.Linq;

namespace AIQuotaMonitor;

internal sealed class ClaudeTerminalScreen(int width, int height)
{
    private readonly char[][] cells = Enumerable.Range(0, height).Select(_ => new char[width]).ToArray();
    private int row;
    private int column;
    private string pending = "";

    public string[] Lines => cells.Select(line => new string(line).Replace('\0', ' ').Trim()).ToArray();

    public void Apply(string chunk)
    {
        var text = pending + chunk;
        pending = "";
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\x1b')
            {
                var end = EscapeEnd(text, index);
                if (end < 0)
                {
                    pending = text[index..];
                    return;
                }

                if (text[index + 1] == '[')
                    ApplyControl(text.AsSpan(index + 2, end - index - 2), text[end]);
                index = end;
                continue;
            }

            switch (character)
            {
                case '\r': column = 0; break;
                case '\n': NextRow(); break;
                case '\b': column = Math.Max(0, column - 1); break;
                case '\t': column = Math.Min(width - 1, (column / 8 + 1) * 8); break;
                default:
                    if (char.IsControl(character))
                        break;
                    if (column == width)
                    {
                        column = 0;
                        NextRow();
                    }

                    cells[row][column++] = character;
                    break;
            }
        }
    }

    private static int EscapeEnd(string text, int start)
    {
        if (start + 1 >= text.Length)
            return -1;

        var kind = text[start + 1];
        if (kind == '[')
        {
            for (var index = start + 2; index < text.Length; index++)
                if (text[index] is >= '@' and <= '~')
                    return index;
            return -1;
        }

        if (kind == ']')
        {
            for (var index = start + 2; index < text.Length; index++)
            {
                if (text[index] == '\a')
                    return index;
                if (text[index] == '\x1b' && index + 1 < text.Length && text[index + 1] == '\\')
                    return index + 1;
            }

            return -1;
        }

        return start + 1;
    }

    private void ApplyControl(ReadOnlySpan<char> args, char command)
    {
        var separator = args.IndexOf(';');
        var first = Number(separator < 0 ? args : args[..separator]);
        var second = separator < 0 ? 0 : Number(args[(separator + 1)..]);
        var step = Math.Max(1, first);
        switch (command)
        {
            case 'H':
            case 'f':
                row = Math.Clamp(first - 1, 0, height - 1);
                column = Math.Clamp(second - 1, 0, width - 1);
                break;
            case 'A': row = Math.Max(0, row - step); break;
            case 'B': row = Math.Min(height - 1, row + step); break;
            case 'C': column = (int)Math.Min(width - 1, (long)column + step); break;
            case 'D': column = Math.Max(0, column - step); break;
            case 'G': column = Math.Clamp(first - 1, 0, width - 1); break;
            case 'd': row = Math.Clamp(first - 1, 0, height - 1); break;
            case 'J':
                if (first == 2 || first == 3)
                {
                    foreach (var line in cells)
                        Array.Clear(line);
                }
                else if (first == 0)
                {
                    Array.Clear(cells[row], column, width - column);
                    for (var index = row + 1; index < height; index++)
                        Array.Clear(cells[index]);
                }
                break;
            case 'K':
                if (first == 0)
                    Array.Clear(cells[row], column, width - column);
                else if (first == 1)
                    Array.Clear(cells[row], 0, Math.Min(width, column + 1));
                else if (first == 2)
                    Array.Clear(cells[row]);
                break;
        }
    }

    private void NextRow()
    {
        if (row < height - 1)
            row++;
        else
        {
            var first = cells[0];
            Array.Copy(cells, 1, cells, 0, height - 1);
            Array.Clear(first);
            cells[^1] = first;
        }
    }

    private static int Number(ReadOnlySpan<char> value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
}
