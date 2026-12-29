import 'package:craftos_mobile/billing/payment_demo_samples.dart';
import 'package:craftos_mobile/billing/payment_preview.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:material_ui/material_ui.dart';

/// Standalone demo. Only the example choice survives a rebuild.
class PaymentStatusDemo extends StatefulWidget {
  const PaymentStatusDemo({super.key});

  @override
  State<PaymentStatusDemo> createState() => _PaymentStatusDemoState();
}

class _PaymentStatusDemoState extends State<PaymentStatusDemo> {
  PaymentExample _example = PaymentExample.draft;

  @override
  Widget build(BuildContext context) {
    final sample = _example.sample;
    final preview = previewPayment(sample.selected, sample.source);
    final doc = preview.source?.document;
    final tx = preview.source?.transaction;
    final unavailable = preview.status == PaymentPreviewStatus.unknown;
    final detail = [
      preview.display,
      if (unavailable) 'Kein verlässlicher Belegstand verfügbar.',
      if (doc != null && tx != null)
        'Testkasse · ${doc.number} · Belegrevision ${doc.revision} · Kontorevision ${tx.revision}',
    ].join('\n');
    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(CraftDesign.space4),
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: CraftPanel(
                title: 'Demo · Zahlungsstatus',
                children: [
                  const Text(
                    'Wähle ein unabhängiges Beispiel. Alle Angaben sind erfunden. Die Auswahl löst keine Zahlung aus.',
                  ),
                  const SizedBox(height: CraftDesign.space4),
                  Wrap(
                    spacing: CraftDesign.space2,
                    runSpacing: CraftDesign.space2,
                    children: [
                      for (final example in PaymentExample.values)
                        MergeSemantics(
                          child: Semantics(
                            selected: _example == example,
                            child: OutlinedButton.icon(
                              icon: _example == example
                                  ? const ExcludeSemantics(
                                      child: Icon(Icons.check, size: 18),
                                    )
                                  : null,
                              label: Text(example.label),
                              onPressed: () =>
                                  setState(() => _example = example),
                            ),
                          ),
                        ),
                    ],
                  ),
                  const SizedBox(height: CraftDesign.space4),
                  CraftStatusNotice(
                    tone: unavailable ? CraftTone.warning : CraftTone.neutral,
                    label: 'Beispiel · ${_example.label}',
                    detail: detail,
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
