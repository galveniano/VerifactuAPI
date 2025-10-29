using System.Security.Cryptography.X509Certificates;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using VeriFactu.Config;
using VeriFactu.Business;
using VeriFactu.Xml.Factu.Alta;
using VerifactuAPI.Models;

var builder = WebApplication.CreateBuilder(args);

// 🔹 Configurar logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.SetMinimumLevel(LogLevel.Information);

var app = builder.Build();
var logger = app.Logger; // <--- logger de la app

// 🔐 Cargar certificado
var cert = new X509Certificate2(
    "/Users/usuario/Downloads/GALVEZ_GRINAN_FRANCISCO___77838416E.p12",
    "", //password
    X509KeyStorageFlags.Exportable | X509KeyStorageFlags.PersistKeySet
);

Settings.Current.CertificateThumbprint = cert.Thumbprint;
Settings.Current.SkipNifAeatValidation = true;
Settings.Current.SkipViesVatNumberValidation = true;
Settings.Current.OutboxPath = "/Users/usuario/RiderProjects/VarifactuApiData";
Settings.Current.OutboxPath = "/Users/usuario/RiderProjects/Varifactu/Outbox/";
Settings.Current.InvoicePath = "/Users/usuario/RiderProjects/Varifactu/Invoices/";
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

app.MapGet("/", () => "API VeriFactu activa ✅");

app.MapPost("/api/facturas", (FacturaRequest req) =>
{
    logger.LogInformation("📌 Recibida petición para generar factura: {Numero}", req.Numero);
    logger.LogInformation("Buyer: {BuyerName} ({BuyerId})", req.BuyerName, req.BuyerId);

    var invoice = new Invoice(req.Numero, req.Fecha, req.SellerId)
    {
        InvoiceType = TipoFactura.F1,
        SellerName = req.SellerName,
        BuyerID = req.BuyerId,
        BuyerIDType = req.BuyerIdType,
        BuyerCountryID = req.BuyerCountryId,
        BuyerName = req.BuyerName,
        Text = req.Concepto,
        TaxItems = req.Impuestos.Select(t => new TaxItem()
        {
            TaxRate = t.Tasa,
            TaxBase = t.Base,
            TaxAmount = t.Importe
        }).ToList()
    };

    try
    {
        logger.LogInformation("💾 Enviando factura a VeriFactu...");
        var invoiceEntry = new InvoiceEntry(invoice);
        invoiceEntry.Save();

        logger.LogInformation("📊 Estado AEAT: {Status}", invoiceEntry.Status);
        logger.LogInformation("CSV: {CSV}", invoiceEntry.CSV);
        if(!string.IsNullOrEmpty(invoiceEntry.ErrorDescription))
            logger.LogError("Error AEAT: {Error}", invoiceEntry.ErrorDescription);
        if(!string.IsNullOrEmpty(invoiceEntry.Response))
            logger.LogInformation("Respuesta completa AEAT:\n{Response}", invoiceEntry.Response);

        if(invoiceEntry.Status != "Correcto")
        {
            return Results.BadRequest(new {
                Estado = invoiceEntry.Status,
                Error = invoiceEntry.ErrorDescription,
                Respuesta = invoiceEntry.Response
            });
        }

        var registro = invoice.GetRegistroAlta();

        // Obtenemos la imágen del QR
        var bmQr = registro.GetValidateQr();
        logger.LogInformation("✅ QR generado correctamente");

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(12));

                page.Header().Text($"Factura Rectificativa: {invoice.InvoiceID}").FontSize(18).Bold();

                page.Content().Column(col =>
                {
                    col.Item().Text($"Emisor: {invoice.SellerName} ({invoice.SellerID})");
                    col.Item().Text($"Receptor: {invoice.BuyerName} ({invoice.BuyerID})");
                    col.Item().Text($"Fecha: {invoice.InvoiceDate:dd-MM-yyyy}");
                    col.Item().Text($"Concepto: {invoice.Text}");

                    col.Item().Text("Impuestos:");
                    foreach(var tax in invoice.TaxItems)
                    {
                        col.Item().Text($"- Base: {tax.TaxBase}, IVA {tax.TaxRate}%, Importe: {tax.TaxAmount}");
                    }

                    col.Item().Image(bmQr);
                    col.Item().Text($"CSV: {invoiceEntry.CSV}").FontSize(10);
                });

                page.Footer().AlignCenter().Text("Generado con VeriFactu - Entorno DEV / Sandbox");
            });
        }).GeneratePdf();

        logger.LogInformation("📄 PDF generado: {InvoiceId}.pdf", invoice.InvoiceID);

        return Results.File(pdfBytes, "application/pdf", $"{invoice.InvoiceID}.pdf");
    }
    catch(Exception ex)
    {
        logger.LogError(ex, "💥 Error generando la factura {Numero}", req.Numero);
        return Results.Problem(ex.Message);
    }
});

app.Run();
