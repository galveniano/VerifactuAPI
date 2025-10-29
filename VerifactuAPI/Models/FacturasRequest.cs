using VeriFactu.Xml.Factu;

namespace VerifactuAPI.Models;

public record FacturaRequest(
    string Numero,
    DateTime Fecha,
    string SellerId,
    string SellerName,
    string BuyerId,
    IDType BuyerIdType,
    string BuyerCountryId,
    string BuyerName,
    string Concepto,
    List<Impuesto> Impuestos
);

public record Impuesto(decimal Base, decimal Tasa, decimal Importe);