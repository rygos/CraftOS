import 'package:craftos_mobile/system_connection.dart';
import 'package:material_ui/material_ui.dart';

class SystemPanel extends StatelessWidget {
  const SystemPanel({required this.status, super.key});

  final SystemConnection? status;

  @override
  Widget build(BuildContext context) {
    final String detail;
    if (status == null) {
      detail = 'Verbindung wird geprüft';
    } else if (status == const SystemConnection.ready()) {
      detail = 'System-API bereit. Produkt CraftOS, Schnittstelle v1.';
    } else if (status == const SystemConnection.degraded()) {
      detail = 'System-API erreichbar, nicht bereit. Produkt CraftOS, Schnittstelle v1.';
    } else {
      detail = 'System-API nicht erreichbar';
    }
    return Scaffold(
      body: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text('CraftOS', style: Theme.of(context).textTheme.headlineMedium),
              const SizedBox(height: 8),
              const Text('Technische Grundansicht. Keine Anmeldung und keine Mandantendaten.'),
              const SizedBox(height: 24),
              Text('System-API', style: Theme.of(context).textTheme.titleMedium),
              const SizedBox(height: 8),
              Text(detail),
            ],
          ),
        ),
      ),
    );
  }
}
