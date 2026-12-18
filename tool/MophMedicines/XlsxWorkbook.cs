using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace MophMedicines;

internal static class XlsxWorkbook
{
    private static readonly string[] Headers =
    [
        "Name",
        "Ingredients",
        "Dosage",
        "Pharmaceutical form",
        "Code",
        "Registration number",
        "Registration date",
        "Presentation",
        "Route of administration",
        "Agent",
        "Manufacturer",
        "Country",
        "No.",
        "Drug ID",
        "ATC",
        "B/G",
        "Public price (LBP)",
        "Price as listed",
        "Pharmacist margin",
        "Stratum",
        "Responsible party",
        "Responsible party country",
        "Index date",
        "Status",
    ];

    private static readonly double[] Widths =
    [
        42, 46, 16, 38, 12, 22, 18, 18, 28, 36, 36, 16, 8, 12, 12, 10, 22, 18, 18, 12, 32, 26, 14, 14,
    ];

    public static void Write(string path, IReadOnlyList<SheetRow> rows)
    {
        Save(path, "Medicines", Sheet(rows));
    }

    public static void WriteTable(string path, string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        Save(path, sheetName, TableSheet(headers, rows));
    }

    private static void Save(string path, string sheetName, string sheetXml)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        WriteEntry(zip, "[Content_Types].xml", ContentTypes());
        WriteEntry(zip, "_rels/.rels", RootRels());
        WriteEntry(zip, "xl/workbook.xml", Workbook(sheetName));
        WriteEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRels());
        WriteEntry(zip, "xl/styles.xml", Styles());
        WriteEntry(zip, "xl/worksheets/sheet1.xml", sheetXml);
    }

    private static string TableSheet(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var lastRow = rows.Count + 1;
        var lastCol = CellRef(headers.Count, 1);
        lastCol = lastCol[..^1];
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        xml.Append("<cols>");
        for (var i = 0; i < headers.Count; i++)
        {
            var width = Math.Clamp(headers[i].Length + 6, 12, 42);
            xml.Append(CultureInfo.InvariantCulture, $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{width}\" customWidth=\"1\"/>");
        }
        xml.Append("</cols><sheetData>");
        xml.Append("<row r=\"1\" ht=\"32\" customHeight=\"1\">");
        for (var i = 0; i < headers.Count; i++)
        {
            AppendText(xml, CellRef(i + 1, 1), headers[i], 1);
        }
        xml.Append("</row>");

        for (var r = 0; r < rows.Count; r++)
        {
            var excelRow = r + 2;
            xml.Append(CultureInfo.InvariantCulture, $"<row r=\"{excelRow}\">");
            for (var c = 0; c < headers.Count; c++)
            {
                var value = c < rows[r].Count ? rows[r][c] : "";
                AppendText(xml, CellRef(c + 1, excelRow), value, 0);
            }
            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        xml.Append(CultureInfo.InvariantCulture, $"<autoFilter ref=\"A1:{lastCol}{lastRow}\"/>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    private static string Sheet(IReadOnlyList<SheetRow> rows)
    {
        var lastRow = rows.Count + 1;
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        xml.Append("<cols>");
        for (var i = 0; i < Widths.Length; i++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{Widths[i]}\" customWidth=\"1\"/>");
        }
        xml.Append("</cols><sheetData>");

        xml.Append("<row r=\"1\" ht=\"32\" customHeight=\"1\">");
        for (var i = 0; i < Headers.Length; i++)
        {
            AppendText(xml, CellRef(i + 1, 1), Headers[i], 1);
        }
        xml.Append("</row>");

        for (var r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            var excelRow = r + 2;
            xml.Append(CultureInfo.InvariantCulture, $"<row r=\"{excelRow}\">");
            AppendText(xml, CellRef(1, excelRow), row.Name, 0);
            AppendText(xml, CellRef(2, excelRow), row.Ingredients, 0);
            AppendText(xml, CellRef(3, excelRow), row.Dosage, 0);
            AppendText(xml, CellRef(4, excelRow), row.Form, 0);
            AppendText(xml, CellRef(5, excelRow), row.Code, 0);
            AppendText(xml, CellRef(6, excelRow), row.RegistrationNumber, 0);
            if (row.RegistrationDate is DateTime date)
            {
                AppendNumber(xml, CellRef(7, excelRow), ExcelDate(date), 5);
            }
            else
            {
                AppendText(xml, CellRef(7, excelRow), Convert.ToString(row.RegistrationDate, CultureInfo.InvariantCulture) ?? "", 0);
            }
            AppendText(xml, CellRef(8, excelRow), row.Presentation, 0);
            AppendText(xml, CellRef(9, excelRow), row.Route, 0);
            AppendText(xml, CellRef(10, excelRow), row.Agent, 0);
            AppendText(xml, CellRef(11, excelRow), row.Manufacturer, 0);
            AppendText(xml, CellRef(12, excelRow), row.Country, 0);
            AppendNumber(xml, CellRef(13, excelRow), row.Number, 2);
            AppendNumber(xml, CellRef(14, excelRow), row.DrugId, 2);
            AppendText(xml, CellRef(15, excelRow), row.Atc, 0);
            AppendText(xml, CellRef(16, excelRow), row.Bg, 0);
            if (row.Price is double price)
            {
                AppendNumber(xml, CellRef(17, excelRow), price, 3);
            }
            else
            {
                AppendText(xml, CellRef(17, excelRow), "", 0);
            }
            AppendText(xml, CellRef(18, excelRow), row.PriceText, 0);
            if (row.PharmacistMargin is double margin)
            {
                AppendNumber(xml, CellRef(19, excelRow), margin, 4);
            }
            else
            {
                AppendText(xml, CellRef(19, excelRow), "", 0);
            }
            AppendText(xml, CellRef(20, excelRow), row.Stratum, 0);
            AppendText(xml, CellRef(21, excelRow), row.ResponsibleParty, 0);
            AppendText(xml, CellRef(22, excelRow), row.ResponsiblePartyCountry, 0);
            AppendText(xml, CellRef(23, excelRow), row.IndexDate, 0);
            AppendText(xml, CellRef(24, excelRow), row.Status, 0);
            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        xml.Append(CultureInfo.InvariantCulture, $"<autoFilter ref=\"A1:X{lastRow}\"/>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    private static void AppendText(StringBuilder xml, string reference, string value, int style)
    {
        xml.Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(value)}</t></is></c>");
    }

    private static void AppendNumber(StringBuilder xml, string reference, double value, int style)
    {
        xml.Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\" s=\"{style}\"><v>{value.ToString(CultureInfo.InvariantCulture)}</v></c>");
    }

    private static string CellRef(int column, int row)
    {
        var name = "";
        var n = column;
        while (n > 0)
        {
            n--;
            name = (char)('A' + (n % 26)) + name;
            n /= 26;
        }

        return name + row.ToString(CultureInfo.InvariantCulture);
    }

    private static double ExcelDate(DateTime date)
    {
        return (date.Date - new DateTime(1899, 12, 30)).TotalDays;
    }

    private static string Escape(string value)
    {
        var clean = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (XmlConvert.IsXmlChar(ch))
            {
                clean.Append(ch);
            }
        }

        return clean.ToString()
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;");
    }

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string ContentTypes() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
          <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
          <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
        </Types>
        """;

    private static string RootRels() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private static string Workbook(string sheetName)
    {
        var safe = Escape(sheetName.Length == 0 ? "Sheet1" : sheetName[..Math.Min(sheetName.Length, 31)]);
        return $"""
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
          <sheets>
            <sheet name="{safe}" sheetId="1" r:id="rId1"/>
          </sheets>
        </workbook>
        """;
    }

    private static string WorkbookRels() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
          <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
        </Relationships>
        """;

    private static string Styles() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="2">
            <numFmt numFmtId="164" formatCode="#,##0"/>
            <numFmt numFmtId="165" formatCode="YYYY-MM-DD"/>
          </numFmts>
          <fonts count="2">
            <font><sz val="11"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
          </fonts>
          <fills count="3">
            <fill><patternFill patternType="none"/></fill>
            <fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FF1F4E79"/><bgColor indexed="64"/></patternFill></fill>
          </fills>
          <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="6">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
            <xf numFmtId="1" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="2" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
          </cellXfs>
        </styleSheet>
        """;
}
