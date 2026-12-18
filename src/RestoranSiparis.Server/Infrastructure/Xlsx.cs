using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace RestoranSiparis.Server.Infrastructure;

/// <summary>Excel'de para olarak görünen kuruş tutarı.</summary>
public record Money(long Kurus);
/// <summary>Kalın yazılan başlık.</summary>
public record Heading(string Text);
/// <param name="Widths">Sütun genişlikleri, karakter olarak.</param>
/// <param name="Rows">Hücreler: string, int, Money, Heading, DateOnly veya DateTime.</param>
public record Sheet(string Name, double[] Widths, List<object[]> Rows);

/// <summary>Basit tabloları Excel dosyasına (.xlsx) yazar.</summary>
public static class Xlsx
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Types = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

    // Styles içindeki cellXfs sırası
    private const string HeadingStyle = "1", MoneyStyle = "2", DateStyle = "3", DateTimeStyle = "4";
    private const string Styles =
        $"""
        <styleSheet xmlns="{Main}">
          <numFmts count="3">
            <numFmt numFmtId="164" formatCode="#,##0.00"/>
            <numFmt numFmtId="165" formatCode="dd\.mm\.yyyy"/>
            <numFmt numFmtId="166" formatCode="dd\.mm\.yyyy\ hh:mm"/>
          </numFmts>
          <fonts count="2">
            <font><sz val="11"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><name val="Calibri"/></font>
          </fonts>
          <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
          <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="5">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
          </cellXfs>
        </styleSheet>
        """;

    public static byte[] Create(List<Sheet> sheets)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            var numbers = Enumerable.Range(1, sheets.Count).ToList();
            Write(zip, "[Content_Types].xml", xml =>
            {
                xml.WriteStartElement("Types", "http://schemas.openxmlformats.org/package/2006/content-types");
                Element(xml, "Default", ("Extension", "rels"), ("ContentType", "application/vnd.openxmlformats-package.relationships+xml"));
                Element(xml, "Default", ("Extension", "xml"), ("ContentType", "application/xml"));
                Element(xml, "Override", ("PartName", "/xl/workbook.xml"), ("ContentType", Types + "sheet.main+xml"));
                Element(xml, "Override", ("PartName", "/xl/styles.xml"), ("ContentType", Types + "styles+xml"));
                foreach (var n in numbers)
                    Element(xml, "Override", ("PartName", $"/xl/worksheets/sheet{n}.xml"), ("ContentType", Types + "worksheet+xml"));
            });
            Write(zip, "_rels/.rels", xml =>
            {
                xml.WriteStartElement("Relationships", PackageRelations);
                Relation(xml, "r1", "officeDocument", "xl/workbook.xml");
            });
            Write(zip, "xl/_rels/workbook.xml.rels", xml =>
            {
                xml.WriteStartElement("Relationships", PackageRelations);
                Relation(xml, "stil", "styles", "styles.xml");
                foreach (var n in numbers) Relation(xml, $"r{n}", "worksheet", $"worksheets/sheet{n}.xml");
            });
            Write(zip, "xl/workbook.xml", xml =>
            {
                xml.WriteStartElement("workbook", Main);
                xml.WriteStartElement("sheets", Main);
                foreach (var n in numbers)
                {
                    xml.WriteStartElement("sheet", Main);
                    xml.WriteAttributeString("name", sheets[n - 1].Name);
                    xml.WriteAttributeString("sheetId", n.ToString(CultureInfo.InvariantCulture));
                    xml.WriteAttributeString("r", "id", Relations, $"r{n}");
                    xml.WriteEndElement();
                }
            });
            using (var styles = new StreamWriter(zip.CreateEntry("xl/styles.xml").Open())) styles.Write(Styles);
            foreach (var n in numbers) Write(zip, $"xl/worksheets/sheet{n}.xml", xml => WriteSheet(xml, sheets[n - 1]));
        }
        return file.ToArray();
    }

    private static void WriteSheet(XmlWriter xml, Sheet sheet)
    {
        xml.WriteStartElement("worksheet", Main);
        xml.WriteStartElement("cols", Main);
        for (var i = 0; i < sheet.Widths.Length; i++)
        {
            var number = (i + 1).ToString(CultureInfo.InvariantCulture);
            Element(xml, "col", ("min", number), ("max", number), ("width", sheet.Widths[i].ToString(CultureInfo.InvariantCulture)), ("customWidth", "1"));
        }
        xml.WriteEndElement();
        xml.WriteStartElement("sheetData", Main);
        foreach (var row in sheet.Rows)
        {
            xml.WriteStartElement("row", Main);
            foreach (var cell in row) WriteCell(xml, cell);
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    }

    private static void WriteCell(XmlWriter xml, object value)
    {
        xml.WriteStartElement("c", Main);
        switch (value)
        {
            case Heading heading: Text(heading.Text, HeadingStyle); break;
            case string text: Text(text, null); break;
            case int number: Number(number, null); break;
            case Money money: Number(money.Kurus / 100m, MoneyStyle); break;
            case DateOnly date: Number((decimal)date.ToDateTime(default).ToOADate(), DateStyle); break;
            case DateTime moment: Number((decimal)moment.ToOADate(), DateTimeStyle); break;
            default: throw new ArgumentException($"Desteklenmeyen hücre: {value.GetType()}");
        }
        xml.WriteEndElement();

        void Text(string text, string? style)
        {
            if (style is not null) xml.WriteAttributeString("s", style);
            // Hücre metin olarak işaretlenir; "=" ile başlayan bir not formül gibi çalışmaz.
            xml.WriteAttributeString("t", "inlineStr");
            xml.WriteStartElement("is", Main);
            xml.WriteElementString("t", Main, string.Concat(text.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c))));
            xml.WriteEndElement();
        }

        void Number(decimal number, string? style)
        {
            if (style is not null) xml.WriteAttributeString("s", style);
            xml.WriteElementString("v", Main, number.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void Write(ZipArchive zip, string name, Action<XmlWriter> write)
    {
        using var stream = zip.CreateEntry(name).Open();
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        xml.WriteStartDocument(standalone: true);
        write(xml);
        xml.WriteEndDocument();
    }

    /// <summary>İçinde bulunulan öğeyle aynı ad alanında, alt öğesi olmayan bir öğe yazar.</summary>
    private static void Element(XmlWriter xml, string name, params (string Name, string Value)[] attributes)
    {
        xml.WriteStartElement(name, null);
        foreach (var attribute in attributes) xml.WriteAttributeString(attribute.Name, attribute.Value);
        xml.WriteEndElement();
    }

    private static void Relation(XmlWriter xml, string id, string type, string target) =>
        Element(xml, "Relationship", ("Id", id), ("Type", $"{Relations}/{type}"), ("Target", target));
}
