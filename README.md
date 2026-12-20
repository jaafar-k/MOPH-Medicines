# MOPH registered medicines

This project keeps the Lebanese Ministry of Public Health registered-medicines directory in one Excel sheet.

Source directory: https://moph.gov.lb/s/content/ujcwr2

## File to send

Send one of these Windows programs. Both need Microsoft Edge or Google Chrome, which most Windows computers already have.

- `MOPH-Medicines.exe` includes .NET. Use this when the computer should not need a separate .NET install.
- `MOPH-Medicines-app.exe` is the app only. It needs the .NET 10 Desktop Runtime for Windows x64.

1. Double-click `MOPH-Medicines.exe`.
2. If Windows says the publisher is unknown, choose More info, then Run anyway.
3. Leave **جلب التفاصيل الإضافية لكل دواء** checked to include the extra medicine fields. Clear it to save only the directory columns.
4. Click **تحديث ملف الإكسل**. The window text is in Arabic.
5. Leave the browser window and the program open until the Excel file opens.
6. The file is saved in `Documents\MOPH medicines` as `MOPH medicines` plus the date and time.

## Table from one page

The second tab, **جدول من صفحة**, takes a page address, keeps an `http` or `https` link, and lists the HTML tables on that single page. Choose one table and save it as Excel in `Documents\جداول الصفحات`. Pages split across several pages are not collected yet.

With the extra details checked, the update takes several minutes. Each run downloads the current list, so the Excel file matches the ministry directory at that moment.

`moph-registered-medicines.xlsx` is an earlier export of the same directory, kept here for reference.

## Rebuild the Windows program

```bash
dotnet publish tool/MophMedicines/MophMedicines.csproj -c Release -r win-x64 --self-contained true -p:EnableWindowsTargeting=true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
dotnet publish tool/MophMedicines/MophMedicines.csproj -c Release -r win-x64 --self-contained false -p:EnableWindowsTargeting=true -p:PublishSingleFile=true -p:DebugType=None
```
