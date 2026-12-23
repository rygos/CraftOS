import 'package:craftos_mobile/craft_bar.dart';
import 'package:craftos_mobile/auth/personal_online_page.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/measurement_page.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:material_ui/material_ui.dart';

class SystemPanel extends StatelessWidget {
  const SystemPanel({
    required this.status,
    this.onRetry,
    this.onModeChange,
    this.personalOrigin,
    super.key,
  });

  final SystemConnection? status;
  final VoidCallback? onRetry;
  final VoidCallback? onModeChange;
  final Uri? personalOrigin;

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
    final intro = Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        ExcludeSemantics(
          child: Icon(
            Icons.dns_outlined,
            size: 32,
            color: theme.colorScheme.primary,
          ),
        ),
        const SizedBox(height: CraftDesign.space4),
        Semantics(
          header: true,
          child: Text(
            'Systemstatus',
            style: theme.textTheme.headlineMedium?.copyWith(
              color: theme.colorScheme.onSurface,
              fontWeight: FontWeight.w700,
              letterSpacing: -0.5,
            ),
          ),
        ),
        const SizedBox(height: CraftDesign.space2),
        Text(
          'Verbindung zum CraftOS-Server',
          style: theme.textTheme.bodyLarge?.copyWith(
            color: theme.colorScheme.onSurfaceVariant,
          ),
        ),
      ],
    );
    final panel = CraftPanel(
      title: 'System-API',
      children: [
        CraftStatusNotice(tone: tone, label: label, detail: detail),
        if (onRetry case final retry?) ...[
          const SizedBox(height: CraftDesign.space6),
          CraftActionButton(
            label: 'Verbindung erneut prüfen',
            busy: status == null,
            onPressed: retry,
          ),
        ],
      ],
    );
    final tools = Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        panel,
        const SizedBox(height: CraftDesign.space4),
        OutlinedButton.icon(
          icon: const Icon(Icons.square_foot_outlined, size: 22),
          label: const Text('Manuelles Aufmaß'),
          onPressed: () => Navigator.of(context).push(
            MaterialPageRoute<void>(
              builder: (_) => MeasurementPage(onModeChange: onModeChange),
            ),
          ),
        ),
        if (personalOrigin case final origin?) ...[
          const SizedBox(height: CraftDesign.space4),
          OutlinedButton.icon(
            icon: const Icon(Icons.person_outline, size: 22),
            label: const Text('Persönlich anmelden'),
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(
                builder: (_) => PersonalOnlinePage(
                  origin: origin,
                  onModeChange: onModeChange,
                ),
              ),
            ),
          ),
        ],
      ],
    );
    return Scaffold(
      body: SafeArea(
        child: Column(
          children: [
            CraftBar(onModeChange: onModeChange),
            Expanded(
              child: ListView(
                padding: const EdgeInsets.symmetric(
                  horizontal: CraftDesign.space4,
                  vertical: CraftDesign.space8,
                ),
                children: [
                  Center(
                    child: ConstrainedBox(
                      constraints: const BoxConstraints(maxWidth: 832),
                      child: LayoutBuilder(
                        builder: (context, bounds) {
                          if (bounds.maxWidth >= 720 &&
                              MediaQuery.textScalerOf(context).scale(16) <=
                                  21) {
                            return Row(
                              children: [
                                Expanded(flex: 4, child: intro),
                                const SizedBox(width: CraftDesign.space8),
                                Expanded(flex: 5, child: tools),
                              ],
                            );
                          }
                          return ConstrainedBox(
                            constraints: const BoxConstraints(maxWidth: 520),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.stretch,
                              children: [
                                intro,
                                const SizedBox(height: CraftDesign.space6),
                                tools,
                              ],
                            ),
                          );
                        },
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
