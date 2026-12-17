import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:craftos_mobile/system_panel.dart';
import 'package:material_ui/material_ui.dart';

void main() {
  runApp(const MainApp());
}

class MainApp extends StatefulWidget {
  const MainApp({super.key, this.connection});

  final Future<SystemConnection> Function()? connection;

  @override
  State<MainApp> createState() => _MainAppState();
}

class _MainAppState extends State<MainApp> {
  SystemConnection? _status;
  ThemeMode _mode = ThemeMode.light;

  @override
  void initState() {
    super.initState();
    _checkConnection();
  }

  void _checkConnection() {
    _load().then((value) {
      if (mounted) setState(() => _status = value);
    });
  }

  Future<SystemConnection> _load() async {
    try {
      final supplied = widget.connection;
      if (supplied != null) return await supplied();
      return await readSystemConnection(
        Uri.parse(
          const String.fromEnvironment(
            'CRAFTOS_API_BASE',
            defaultValue: 'http://127.0.0.1:5180',
          ),
        ),
      );
    } catch (_) {
      return const SystemConnection.unreachable();
    }
  }

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'CraftOS',
      debugShowCheckedModeBanner: false,
      theme: CraftDesign.theme(Brightness.light),
      darkTheme: CraftDesign.theme(Brightness.dark),
      themeMode: _mode,
      home: SystemPanel(
        status: _status,
        onRetry: _retry,
        onModeChange: () => setState(() {
          _mode = _mode == ThemeMode.dark ? ThemeMode.light : ThemeMode.dark;
        }),
      ),
    );
  }

  void _retry() {
    if (_status == null) return;
    setState(() => _status = null);
    _checkConnection();
  }
}
