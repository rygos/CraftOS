using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.VisualBasic.FileIO;

namespace CraftOS.Integrations;

public sealed class TableException(int row = 0) : Exception
{
    public int Row { get; } = row;
}

public static class TabularFile
{
    public const int MaxRows = 200;
    public const int MaxBytes = 1048576;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string[][] Read(string format, string[] headers, byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new TableException();
        try
        {
            if (format == "json") return ReadJson(headers, bytes);
            var cells = format switch
            {
                "csv" => ReadCsv(bytes),
                "xlsx" => Workbook.Read(bytes, headers.Length),
                _ => throw new TableException()
            };
            if (cells.Length is < 2 or > MaxRows + 1 || !cells[0].SequenceEqual(headers)) throw new TableException(1);
            for (var i = 1; i < cells.Length; i++) Validate(headers, cells[i], i + 1);
            return cells[1..];
        }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidDataException or XmlException
            or InvalidOperationException or JsonException or FormatException or OverflowException or NotSupportedException)
        {
            throw new TableException();
        }
    }

    public static byte[] Write(string format, string[] headers, string[][] rows)
    {
        if (rows.Length > MaxRows) throw new TableException();
        for (var i = 0; i < rows.Length; i++) Validate(headers, rows[i], i + 2);
        var bytes = format switch
        {
            "csv" => Utf8.GetBytes("\uFEFF" + string.Concat(rows.Prepend(headers)
                .Select(r => string.Join(';', r.Select(Quote)) + "\r\n"))),
            "json" => JsonSerializer.SerializeToUtf8Bytes(rows.Select(row =>
                headers.Zip(row).ToDictionary(p => p.First, p => p.Second))),
            "xlsx" => Workbook.Write(rows.Prepend(headers)),
            _ => throw new TableException()
        };
        return bytes.Length > MaxBytes ? throw new TableException() : bytes;
    }

    private static void Validate(string[] headers, string[] row, int line)
    {
        if (row.Length != headers.Length ||
            row.Any(v => v.Length > 300 || v.Any(c => char.IsControl(c) || c is '\uFFFE' or '\uFFFF')))
            throw new TableException(line);
    }

    private static string[][] ReadJson(string[] headers, byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 3 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() is 0 or > MaxRows) throw new TableException();
        var rows = new List<string[]>();
        foreach (var item in root.EnumerateArray())
        {
            var line = rows.Count + 2;
            if (item.ValueKind != JsonValueKind.Object || item.EnumerateObject().Count() != headers.Length)
                throw new TableException(line);
            var row = headers.Select(h => item.TryGetProperty(h, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()! : throw new TableException(line)).ToArray();
            Validate(headers, row, line);
            rows.Add(row);
        }
        return rows.ToArray();
    }

    private static bool Escape(string value) =>
        value.StartsWith('~') || (value.TrimStart() is { Length: > 0 } text && "=+-@＝＋－＠".Contains(text[0]));

    private static string Quote(string value) =>
        "\"" + (Escape(value) ? "~" : "") + value.Replace("\"", "\"\"") + "\"";

    private static string Unquote(string value)
    {
        if (value.StartsWith('~') && Escape(value[1..])) return value[1..];
        return value;
    }

    private static string[][] ReadCsv(byte[] bytes)
    {
        var csv = Utf8.GetString(bytes);
        if (csv.StartsWith('\uFEFF')) csv = csv[1..];
        using var reader = new StringReader(csv);
        var rows = new List<string[]>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length is 0 or > 8192 || rows.Count > MaxRows) throw new TableException(rows.Count + 1);
            using var parser = new TextFieldParser(new StringReader(line))
                { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false, TextFieldType = FieldType.Delimited };
            parser.SetDelimiters(";");
            try
            {
                var fields = parser.ReadFields() ?? throw new TableException(rows.Count + 1);
                if (fields.Any(s => s.TrimStart().StartsWith('=') || s.TrimStart().StartsWith('＝')))
                    throw new TableException(rows.Count + 1);
                rows.Add(fields.Select(Unquote).ToArray());
            }
            catch (MalformedLineException) { throw new TableException(rows.Count + 1); }
        }
        return rows.ToArray();
    }
}
