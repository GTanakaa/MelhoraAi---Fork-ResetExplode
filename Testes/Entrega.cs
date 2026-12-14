using ResetExplode;

namespace Testes;

internal static class Entrega
{
    public static void Run()
    {
        var s = DeliveryOpt.Parse("WARNING: x\r\nDO|Internet|DefaultProvider|2147483648|10\r\n");
        T.Assert(s == new DoState("Internet", "DefaultProvider", 2147483648, 10), $"{s}");
        T.Assert(DeliveryOpt.Parse("DO|Lan|DefaultProvider||") == new DoState("Lan", "DefaultProvider", 0, 0), "sem estatística do mês");
        T.Assert(DeliveryOpt.Parse("") == null && DeliveryOpt.Parse("DO||x|1|2") == null && DeliveryOpt.Parse("erro") == null, "saída inválida");

        var (offer, text) = DeliveryOpt.Assess(new("Internet", "DefaultProvider", 2147483648, 0));
        T.Assert(offer && text.Contains("enviou 2.0 GB") || offer && text.Contains("enviou 2,0 GB"), text);
        T.Assert(DeliveryOpt.Assess(new("Internet", "DefaultProvider", 5 << 20, 0)).Text.Contains("enviou 5 MB"), "MB");
        T.Assert(!DeliveryOpt.Assess(new("Internet", "GroupPolicy", 0, 0)).Offer, "política: não mexe");
        T.Assert(!DeliveryOpt.Assess(new("Lan", "DefaultProvider", 0, 0)).Offer && !DeliveryOpt.Assess(new("CdnOnly", "DefaultProvider", 0, 0)).Offer, "já certo");
        T.Assert(!DeliveryOpt.Assess(new("Simple", "DefaultProvider", 0, 0)).Offer, "modo estranho: não mexe");
        T.Assert(DeliveryOpt.SetAsync("Bypass").Result == "modo desconhecido" && DeliveryOpt.SetAsync("Lan; Remove-Item x").Result == "modo desconhecido", "só os três modos");
    }
}
