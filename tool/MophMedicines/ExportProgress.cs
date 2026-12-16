namespace MophMedicines;

internal readonly record struct ExportProgress(string Message, int Current, int Total);

internal readonly record struct ExportResult(string Path, int RowCount);
