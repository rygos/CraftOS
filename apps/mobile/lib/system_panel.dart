import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:material_ui/material_ui.dart';

class SystemPanel extends StatelessWidget {
  const SystemPanel({required this.status, this.onRetry, super.key});

  final SystemConnection? status;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) {
    final (label, detail, tone) = switch (status) {
      null => ('Wird geprüft', 'Verbindung wird geprüft', CraftTone.neutral),
      const SystemConnection.ready() => (
        'Bereit',
        'System-API bereit. Produkt CraftOS, Schnittstelle v1.',
        CraftTone.success,
      ),
      const SystemConnection.degraded() => (
        'Nicht bereit',
        'System-API erreichbar, nicht bereit. Produkt CraftOS, Schnittstelle v1.',
        CraftTone.warning,
      ),
      _ => (
        'Nicht erreichbar',
        'System-API nicht erreichbar',
        CraftTone.danger,
      ),
    };
    final theme = Theme.of(context);
    return Scaffold(
      body: SafeArea(
        child: Column(
          children: [
            ColoredBox(
              color: CraftDesign.brand,
              child: Align(
                alignment: AlignmentDirectional.centerStart,
                child: Padding(
                  padding: const EdgeInsets.symmetric(
                    horizontal: CraftDesign.space4,
                    vertical: CraftDesign.space3,
                  ),
                  child: Text(
                    'Systemstatus',
                    style: theme.textTheme.titleSmall?.copyWith(
                      color: CraftDesign.onBrand,
                    ),
                  ),
                ),
              ),
            ),
            Expanded(
              child: ListView(
                padding: const EdgeInsets.symmetric(
                  horizontal: CraftDesign.space4,
                  vertical: CraftDesign.space8,
                ),
                children: [
                  Center(
                    child: ConstrainedBox(
                      constraints: const BoxConstraints(maxWidth: 560),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Semantics(
                            header: true,
                            child: Text(
                              'CraftOS',
                              style: theme.textTheme.headlineMedium,
                            ),
                          ),
                          const SizedBox(height: CraftDesign.space2),
                          Text(
                            'Technische Grundansicht. Keine Anmeldung und keine Mandantendaten.',
                            style: theme.textTheme.bodyMedium?.copyWith(
                              color: CraftDesign.muted,
                            ),
                          ),
                          const SizedBox(height: CraftDesign.space6),
                          CraftPanel(
                            title: 'System-API',
                            children: [
                              CraftStatusNotice(
                                tone: tone,
                                label: label,
                                detail: detail,
                              ),
                              if (onRetry case final retry?) ...[
                                const SizedBox(height: CraftDesign.space6),
                                CraftActionButton(
                                  label: 'Verbindung erneut prüfen',
                                  busy: status == null,
                                  onPressed: retry,
                                ),
                              ],
                            ],
                          ),
                        ],
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
