using MophMedicines;

if (args.Length == 1 && args[0] == "--writer-sample")
{
    var sample = new SheetRow(
        1, 5757, "V07AB01", "EAU POUR PREPARATION INJECTABLE PROAMP", "G",
        "Water for injection -", "", "Water for injection, irrigation",
        1240367, "1,240,367 ل.ل", "274", "MPB 2271/94", new DateTime(1994, 12, 31),
        "50 x 5ml", "Water for injection, irrigation", "Droguerie Solupharm SAL",
        "Aguettant", "France", 23.08, "A2", "Aguettant", "France", "12/03/2026", "published");
    XlsxWorkbook.Write("/tmp/moph-writer-sample.xlsx", [sample]);
    Console.WriteLine("wrote sample");
    return;
}

if (args.Length >= 1 && args[0] == "--url")
{
    Console.WriteLine(PageUrl.Sanitize(args.Length > 1 ? args[1] : ""));
    return;
}

if (args.Length >= 2 && args[0] == "--tables")
{
    var pageUrl = PageUrl.Sanitize(args[1]);
    Console.WriteLine(pageUrl);
    var tables = await new PageTableExport().ReadAsync(pageUrl, new Progress<string>(Console.WriteLine), CancellationToken.None);
    for (var i = 0; i < tables.Count; i++)
    {
        Console.WriteLine(tables[i].Label(i + 1));
        Console.WriteLine(string.Join(" | ", tables[i].Headers));
        if (tables[i].Rows.Count > 0)
        {
            Console.WriteLine(string.Join(" | ", tables[i].Rows[0]));
        }
    }

    var tableOutput = args.Length > 2 ? args[2] : "/tmp/page-table.xlsx";
    PageTableExport.Save(tableOutput, tables[0]);
    Console.WriteLine("saved " + tableOutput);
    return;
}

var output = args.Length > 0 ? args[0] : "/tmp/moph-check.xlsx";
var export = new MedicineExport();
var progress = new Progress<ExportProgress>(update => Console.WriteLine(update.Message));
var result = await export.RunAsync(output, progress, CancellationToken.None, includeDetails: true);
Console.WriteLine($"saved {result.RowCount} rows to {result.Path}");
