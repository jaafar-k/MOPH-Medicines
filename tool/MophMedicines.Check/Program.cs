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

var output = args.Length > 0 ? args[0] : "/tmp/moph-check.xlsx";
var export = new MedicineExport();
var progress = new Progress<ExportProgress>(update => Console.WriteLine(update.Message));
var result = await export.RunAsync(output, progress, CancellationToken.None, includeDetails: true);
Console.WriteLine($"saved {result.RowCount} rows to {result.Path}");
