using System.Text;

namespace Bohrer.Revit.Infrastructure;

/// <summary>Grava planilhas CSV que o Excel em português abre direto (separador ";" e UTF-8 com BOM).</summary>
internal static class CsvFile
{
    public static void Write(string path, IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var builder = new StringBuilder();
        AppendLine(builder, header);
        foreach (var row in rows)
            AppendLine(builder, row);

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    /// <summary>Remove do nome os caracteres que o Windows não aceita em arquivos.</summary>
    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(character => invalid.Contains(character) ? '_' : character).ToArray()).Trim();
    }

    private static void AppendLine(StringBuilder builder, IReadOnlyList<string> values)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0)
                builder.Append(';');
            builder.Append(Escape(values[i]));
        }

        builder.Append("\r\n");
    }

    private static string Escape(string value) =>
        value.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
}
