using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CraftOS.Integrations;

public static class TestTradePartner
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static readonly Encoding Dos = CodePagesEncodingProvider.Instance.GetEncoding(850)
        ?? throw new NotSupportedException();

    public static TradeResponse Respond(TradeProfile profile, TradeRequest request, DateTime now, string? scenario)
    {
        var key = string.Join("|", profile.Id, request.Partner, request.Article, request.Variant, scenario, request.Order);
        var reference = "T" + Convert.ToHexString(SHA256.HashData(TradeAdapters.Utf8.GetBytes(key)))[..12];
        var article = scenario == "unknown" ? "UNBEKANNT" : request.Article;
        var unit = request.Unit ?? "PCE";
        var date = now.ToString("yyyy-MM-dd", Culture);
        byte[] content;
        switch (profile.Id)
        {
            case "omd":
                reference = request.Article!;
                content = Master(article!, request.MakerNumber!, scenario);
                break;
            case "shk" or "open":
                reference = request.Partner;
                var source = profile.Id == "shk" ? "SHK-TEST" : "OPEN-TEST";
                content = TradeAdapters.Utf8.GetBytes($"""
                    <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
                      <soap:Body><GetAllgemeineAuskunftAntwort>
                        <Schnittstellenversion>2.0</Schnittstellenversion><Serverkennung>{source}</Serverkennung>
                        <Status><Code>10</Code><Meldung>Testantwort</Meldung></Status>
                        <Unternehmen><ID>{request.Partner}</ID><Name>Musterhandel Nord</Name>
                          <Strasse>Handelsweg 12</Strasse><PLZ>24103</PLZ><Ort>Kiel</Ort><Land>DE</Land></Unternehmen>
                      </GetAllgemeineAuskunftAntwort></soap:Body>
                    </soap:Envelope>
                    """);
                break;
            case "ugl":
                content = Ugl(request, reference, article!, unit, now);
                break;
            case "oci":
                content = TradeAdapters.Utf8.GetBytes($"NEW_ITEM-VENDORMAT[1]={Uri.EscapeDataString(article!)}" +
                    $"&NEW_ITEM-DESCRIPTION[1]=Shopartikel+{Uri.EscapeDataString(article!)}&NEW_ITEM-QUANTITY[1]=4.000" +
                    $"&NEW_ITEM-UNIT[1]={unit}&NEW_ITEM-PRICE[1]=32.500&NEW_ITEM-PRICEUNIT[1]=10" +
                    $"&NEW_ITEM-CURRENCY[1]=EUR&NEW_ITEM-EXT_QUOTE_ID[1]={reference}");
                break;
            case "opd":
                content = TradeAdapters.Utf8.GetBytes($"""
                    <PROJECTDATA version="1.1">
                      <PROJECTHEAD><GENERATORINFO>Testkonfigurator</GENERATORINFO><GENERATION_DATE>{date}</GENERATION_DATE>
                        <PROJECTINFO><PROJECTNAME>Montagesatz</PROJECTNAME><PROJECTTYPE>konfiguration</PROJECTTYPE>
                          <IDENTIFICATION_NUMBER type="offer">{reference}</IDENTIFICATION_NUMBER>
                          <DATE type="document">{date}T00:00:00Z</DATE><CURRENCY>EUR</CURRENCY>
                        </PROJECTINFO><PARTY type="supplier"><NAME1>{request.Partner}</NAME1></PARTY>
                      </PROJECTHEAD>
                      <POSITION><POSITIONNUMBER>1</POSITIONNUMBER><POSITION_CHARA>normal</POSITION_CHARA>
                        <PRODUCT><ARTNO>{article}</ARTNO><PRICE>8.25</PRICE><PRICEBASE>1</PRICEBASE>
                          <QU>{unit}</QU><QTY>2</QTY>
                          <SYSTEM_REFERENCE><SYSTEM>variant</SYSTEM><ID>{request.Variant}</ID></SYSTEM_REFERENCE>
                        </PRODUCT>
                      </POSITION>
                    </PROJECTDATA>
                    """);
                break;
            case "edi":
                var number = request.Order!.Split('\'', 4)[2].Split('+')[2];
                content = TradeAdapters.Utf8.GetBytes(Edifact.ExampleReply(request.Account, request.Partner, reference,
                    scenario == "unknown" ? "ANDERER-AUFTRAG" : number, now, scenario == "declined"));
                break;
            default: throw new InvalidDataException();
        }
        return new(request.RequestId, request.Contract, request.Release, request.Standard, request.Account,
            request.Partner, reference, profile.MediaType, content, true);
    }

    private static byte[] Ugl(TradeRequest request, string reference, string article, string unit, DateTime now)
    {
        if (request.Partner.Length > 10 || article.Length > 15 || unit.Length > 3) throw new InvalidDataException();
        var header = $"KOP{request.Account,-10}{request.Partner,-10}PA{request.RequestId.ToString("N")[..15]}" +
            new string(' ', 50) + $"{reference,-15}        EUR04.00{"Testverkauf",-40}" + now.ToString("yyyyMMdd", Culture);
        var row = $"POA00000000010000001000{article,-15}00000003000{"Angebotsposition",-80}" +
            "00000000420" + "0" + "00000001260" + "0000000000" + $"{"1",-18} HN{unit,-3}";
        return Dos.GetBytes(header.PadRight(200) + "\r\n" + row.PadRight(200) + "\r\n" + "END".PadRight(200) + "\r\n");
    }

    private static byte[] Master(string article, string maker, string? scenario)
    {
        var sheet = TradeAdapters.Utf8.GetBytes($"Montagesatz · {article}\nHerstellerartikel {maker}\n" +
            "Anschluss ½ Zoll · Gehäuse aus Messing\nDichtung aus EPDM · Gewindering aus Edelstahl\n" +
            "Musterangaben für den Testbetrieb");
        var documents = new List<object>
        {
            new { type = "DB", filename = "Datenblatt.txt", mediaType = "text/plain", content = sheet }
        };
        if (scenario != "missing") documents.Add(new
        {
            type = "TZ", filename = "Montagesatz.svg", mediaType = "image/svg+xml",
            content = TradeAdapters.Utf8.GetBytes(Diagram)
        });
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            supplierPid = article, manufacturerPid = maker, basic = new { productShortDescr = "Montagesatz · " + article },
            documents, sparepartlists = new[]
            {
                new ProductPart(1, "GH-120", "Ventilgehäuse", 1),
                new ProductPart(2, "DR-12", "Dichtring", 1),
                new ProductPart(3, "GR-12", "Gewindering", 1)
            }
        }, TradeAdapters.Wire);
    }

    private const string Diagram = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 640 220">
          <rect x="0" y="0" width="640" height="220" rx="8" fill="#f8fafc"/>
          <line x1="20" y1="126" x2="620" y2="126" stroke="#90a5ba" stroke-width="1"/>
          <path d="M56 96 L92 96 L113 72 H211 L237 94 H270 V158 H237 L211 180 H113 L92 156 H56 Z" fill="#c6d9e8" stroke="#214665" stroke-width="3"/>
          <path d="M92 96 V156 M113 72 V180 M211 72 V180 M237 94 V158 M66 96 V156 M77 96 V156 M248 94 V158 M259 94 V158" stroke="#214665" stroke-width="2" fill="none"/>
          <path d="M113 72 H211 L196 91 H130 Z" stroke="#214665" stroke-width="2" fill="#f1f7fb"/>
          <path d="M113 180 H211 L196 161 H130 Z" stroke="#214665" stroke-width="2" fill="#96b6cf"/>
          <rect x="353" y="84" width="13" height="84" rx="6" stroke="#224b65" stroke-width="3" fill="#60c9aa"/>
          <path d="M453 86 H509 L523 68 H558 L579 92 V160 L558 184 H523 L509 166 H453 Z" stroke="#214665" stroke-width="3" fill="#cadcea"/>
          <path d="M464 86 V166 M474 86 V166 M484 86 V166 M494 86 V166 M509 86 V166 M523 68 V184 M558 68 V184" stroke="#214665" stroke-width="2" fill="none"/>
          <path d="M160 46 V67 M360 46 V78 M540 46 V63" stroke="#446888" stroke-width="2" fill="none"/>
          <circle cx="160" cy="30" r="16" fill="#214665"/><text x="155" y="36" font-size="18" fill="#ffffff">1</text>
          <circle cx="360" cy="30" r="16" fill="#214665"/><text x="355" y="36" font-size="18" fill="#ffffff">2</text>
          <circle cx="540" cy="30" r="16" fill="#214665"/><text x="535" y="36" font-size="18" fill="#ffffff">3</text>
        </svg>
        """;
}
