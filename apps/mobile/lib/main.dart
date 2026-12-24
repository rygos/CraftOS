import 'package:craftos_mobile/auth/personal_online_page.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:craftos_mobile/system_panel.dart';
import 'package:material_ui/material_ui.dart';

void main() {
  runApp(const MainApp());
}

class MainApp extends StatefulWidget {
  const MainApp({super.key, this.connection, this.apiOrigin});

  final Future<SystemConnection> Function()? connection;
  final Uri? apiOrigin;

  @override
  State<MainApp> createState() => _MainAppState();
}

class _MainAppState extends State<MainApp> {
  SystemConnection? _status;
  ThemeMode _mode = ThemeMode.light;
  bool _personalVisible = false;
  bool _personalOpened = false;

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
      final origin = _origin();
      if (origin == null) return const SystemConnection.unreachable();
      return await readSystemConnection(origin);
    } catch (_) {
      return const SystemConnection.unreachable();
    }
  }

  Uri? _origin() {
    try {
      return widget.apiOrigin ??
          Uri.parse(
            const String.fromEnvironment(
              'CRAFTOS_API_BASE',
              defaultValue: 'http://127.0.0.1:5180',
            ),
          );
    } catch (_) {
      return null;
    }
  }

  @override
  Widget build(BuildContext context) {
    final origin = _origin();
    final personalVisible = _personalVisible && origin != null;
    return MaterialApp(
      title: 'CraftOS',
      debugShowCheckedModeBanner: false,
      theme: CraftDesign.theme(Brightness.light),
      darkTheme: CraftDesign.theme(Brightness.dark),
      themeMode: _mode,
      home: PopScope(
        canPop: !personalVisible,
        onPopInvokedWithResult: (didPop, _) {
          if (!didPop && personalVisible) _hidePersonal();
        },
        child: IndexedStack(
          index: personalVisible ? 1 : 0,
          children: [
            ExcludeFocus(
              excluding: personalVisible,
              child: SystemPanel(
                status: _status,
                visible: !personalVisible,
                personalOrigin: origin,
                onPersonalOpen: personalVisible ? null : () => setState(() {
                  _personalOpened = true;
                  _personalVisible = true;
                }),
                onRetry: personalVisible ? null : _retry,
                onModeChange: personalVisible ? null : _toggleMode,
              ),
            ),
            if (_personalOpened && origin != null)
              ExcludeFocus(
                excluding: !personalVisible,
                child: PersonalOnlinePage(
                  key: ValueKey(origin),
                  origin: origin,
                  visible: personalVisible,
                  onBack: _hidePersonal,
                  onModeChange: _toggleMode,
                ),
              )
            else
              const SizedBox.shrink(),
          ],
        ),
      ),
    );
  }

  void _hidePersonal() {
    FocusManager.instance.primaryFocus?.unfocus();
    setState(() => _personalVisible = false);
  }

  void _toggleMode() {
    setState(() {
      _mode = _mode == ThemeMode.dark ? ThemeMode.light : ThemeMode.dark;
    });
  }

  void _retry() {
    if (_status == null) return;
    setState(() => _status = null);
    _checkConnection();
  }
}
