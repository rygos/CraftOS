using System.Text;
using CraftOS.Billing.Contracts.V1;
using Net.Codecrete.QrCodeGenerator;

namespace CraftOS.Host;

internal sealed class PaymentRenderer : IPaymentRenderer
{
    public byte[] Render(string payload)
    {
        var segments = DataSegment.FromBinaryData(Encoding.UTF8.GetBytes(payload), ECI.UTF8, considerKanjiMode: false);
        return QrCode.EncodeSegments(segments, QrCode.Ecc.Medium, maxVersion: 13, boostEcl: false)
            .ToPngBitmap(border: 4, scale: 8);
    }
}
