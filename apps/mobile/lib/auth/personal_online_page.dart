import 'dart:async';

import 'package:craftos_mobile/craft_bar.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:craftos_mobile/orders/assigned_orders_page.dart';
import 'package:material_ui/material_ui.dart';

import 'own_device_profiles_page.dart';
import 'personal_session.dart';

/// Personal online work only. Offline grants are not implied by this login.
class PersonalOnlinePage extends StatefulWidget {
  const PersonalOnlinePage({
    required this.origin,
    this.onModeChange,
    this.onBack,
    this.visible = true,
    super.key,
  });
  final Uri origin;
  final VoidCallback? onModeChange;
  final VoidCallback? onBack;
  final bool visible;

  @override
  State<PersonalOnlinePage> createState() => _PersonalOnlinePageState();
}

class _PersonalOnlinePageState extends State<PersonalOnlinePage>
    with WidgetsBindingObserver {
  final _handle = TextEditingController();
  final _password = TextEditingController();
  final _code = TextEditingController();
  PersonalOnlineSession? _session;
  StreamSubscription<void>? _subscription;
  TenantChoicePage? _tenants;
  List<OnlineChoice>? _companies;
  AssignedOrderSession? _orders;
  OrderRequest? _login;
  int _epoch = 0;
  int _authAttempt = 0;
  bool _busy = false;
  bool _showDevices = false;
  bool _foreground = true;
  String? _notice;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    final state = WidgetsBinding.instance.lifecycleState;
    _foreground = state == null || state == AppLifecycleState.resumed;
  }

  // The application shell owns this persistent workspace. Hiding it only
  // cancels online view work and clears credentials/selection; explicit
  // logout and actual disposal retain their existing session-loss semantics.
  @override
  void didUpdateWidget(covariant PersonalOnlinePage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.visible == oldWidget.visible) return;
    if (!widget.visible) {
      _epoch++;
      _login?.cancel();
      _login = null;
      _handle.clear();
      _password.clear();
      _code.clear();
      _session?.clearSelection();
      _busy = false;
      _clearChoices();
    } else if (_foreground && _session?.isValid == true) {
      unawaited(_loadTenants());
    } else if (_session != null && _session?.isValid != true) {
      _session!.invalidate();
    }
  }

  void _detach() {
    final prior = _subscription;
    _subscription = null;
    if (prior != null) unawaited(prior.cancel());
  }

  void _clearChoices() {
    _tenants = null;
    _companies = null;
    _orders = null;
    _showDevices = false;
  }

  bool _current(int epoch, PersonalOnlineSession session) =>
      mounted &&
      _foreground &&
      widget.visible &&
      _epoch == epoch &&
      identical(_session, session) &&
      session.isValid;

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    final active = state == AppLifecycleState.resumed;
    if (active == _foreground) return;
    if (!active) {
      _epoch++;
      _login?.cancel();
      _login = null;
      _password.clear();
      _code.clear();
      _session?.leaveForeground();
      if (mounted) {
        setState(() {
          _foreground = false;
          _busy = false;
          _clearChoices();
        });
      }
    } else {
      setState(() => _foreground = true);
      if (_session?.isValid == true && widget.visible) {
        unawaited(_loadTenants());
      } else if (_session != null && _session?.isValid != true) {
        _session!.invalidate();
      }
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _epoch++;
    _login?.cancel();
    _detach();
    final session = _session;
    _session = null;
    if (session != null) unawaited(session.logout());
    _handle.dispose();
    _password.dispose();
    _code.dispose();
    super.dispose();
  }

  Future<void> _signIn() async {
    if (_busy ||
        !_foreground ||
        !widget.visible ||
        !personalHttpsOrigin(widget.origin)) {
      return;
    }
    final handle = _handle.text;
    final password = _password.text;
    final code = _code.text.isEmpty ? null : _code.text;
    _password.clear();
    _code.clear();
    final request = OrderRequest();
    ++_authAttempt;
    final epoch = ++_epoch;
    _login = request;
    setState(() {
      _busy = true;
      _notice = null;
    });
    try {
      final session = await PersonalOnlineSession.signIn(
        widget.origin,
        handle: handle,
        password: password,
        code: code,
        cancellation: request,
      );
      if (!mounted ||
          !_foreground ||
          !widget.visible ||
          epoch != _epoch ||
          request.isCancelled) {
        unawaited(session.logout());
        return;
      }
      _detach();
      _subscription = session.invalidations.listen((_) {
        if (!mounted || !identical(_session, session)) return;
        ++_epoch;
        setState(() {
          _session = null;
          _clearChoices();
          _busy = false;
          _notice = 'Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.';
        });
      });
      setState(() {
        _session = session;
        _busy = false;
        _handle.clear();
      });
      await _loadTenants();
    } catch (_) {
      if (mounted && _foreground && widget.visible && epoch == _epoch) {
        setState(() {
          _busy = false;
          _notice = 'Anmeldung nicht möglich. Prüfe Anmeldedaten, Authenticator-Code und Verbindung.';
        });
      }
    } finally {
      if (identical(_login, request)) _login = null;
    }
  }

  Future<void> _loadTenants({String? after}) async {
    final session = _session;
    if (session == null || !_foreground || !widget.visible) return;
    final epoch = ++_epoch;
    setState(() {
      _busy = true;
      _notice = null;
      _clearChoices();
    });
    try {
      final page = await session.tenants(after: after);
      if (_current(epoch, session)) {
        setState(() {
          _tenants = page;
          _busy = false;
        });
      }
    } catch (_) {
      if (_current(epoch, session)) {
        setState(() {
          _busy = false;
          _notice = 'Mandantenauswahl konnte nicht geladen werden.';
        });
      }
    }
  }

  Future<void> _loadCompanies(OnlineChoice tenant) async {
    final session = _session;
    if (session == null || !_foreground || !widget.visible) return;
    final epoch = ++_epoch;
    setState(() {
      _busy = true;
      _notice = null;
      _companies = null;
      _orders = null;
    });
    try {
      final companies = await session.companies(tenant.id);
      if (_current(epoch, session)) {
        setState(() {
          _companies = companies;
          _busy = false;
        });
      }
    } catch (_) {
      if (_current(epoch, session)) {
        setState(() {
          _busy = false;
          _notice = 'Gesellschaftsauswahl nicht verfügbar.';
        });
      }
    }
  }

  void _selectCompany(OnlineChoice choice) {
    final session = _session;
    if (session == null || !_foreground || !widget.visible) return;
    try {
      final orders = session.selectCompany(choice.id);
      setState(() {
        _orders = orders;
        _showDevices = session.awaitingFirstCheck;
        _notice = null;
      });
    } catch (_) {
      if (mounted && identical(_session, session)) {
        setState(() {
          _orders = null;
          _notice = 'Keine gültige Auswahl.';
        });
      }
    }
  }

  Future<void> _logout() async {
    final session = _session;
    if (session == null) return;
    ++_epoch;
    final authAttempt = ++_authAttempt;
    _detach();
    setState(() {
      _session = null;
      _clearChoices();
      _busy = false;
      _notice = 'Lokal abgemeldet.';
    });
    final revoked = await session.logout();
    if (mounted && authAttempt == _authAttempt && _session == null && !revoked) {
      setState(
        () => _notice = 'Lokal abgemeldet. Server-Widerruf nicht bestätigt.',
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final textStyle = Theme.of(context).textTheme;
    final session = _session;
    final orders = _orders;
    final epoch = _epoch;
    final children = <Widget>[
      Semantics(
        header: true,
        child: Text(
          session == null
              ? 'Persönliche Anmeldung'
              : 'Persönliche Online-Sitzung',
          style: textStyle.headlineSmall,
        ),
      ),
      const SizedBox(height: CraftDesign.space4),
      if (_notice case final notice?)
        Semantics(liveRegion: true, child: Text(notice)),
      if (!_foreground)
        const Text('Online-Ansicht im Hintergrund gesperrt.')
      else if (session == null) ...[
        if (!personalHttpsOrigin(widget.origin))
          const Text(
            'Für die persönliche Anmeldung ist eine konfigurierte HTTPS-Serveradresse erforderlich.',
          )
        else ...[
          TextField(
            controller: _handle,
            decoration: const InputDecoration(labelText: 'Benutzername'),
            enabled: !_busy,
            autocorrect: false,
            enableSuggestions: false,
          ),
          const SizedBox(height: CraftDesign.space4),
          TextField(
            controller: _password,
            decoration: const InputDecoration(labelText: 'Passwort'),
            enabled: !_busy,
            obscureText: true,
            autocorrect: false,
            enableSuggestions: false,
          ),
          const SizedBox(height: CraftDesign.space4),
          TextField(
            controller: _code,
            decoration: const InputDecoration(
              labelText: 'Authenticator-Code (falls aktiviert)',
            ),
            keyboardType: TextInputType.number,
            enabled: !_busy,
            obscureText: true,
            autocorrect: false,
            enableSuggestions: false,
            maxLength: 6,
          ),
          CraftActionButton(
            label: 'Persönlich anmelden',
            busy: _busy,
            onPressed: _signIn,
          ),
        ],
      ] else ...[
        OutlinedButton(onPressed: _logout, child: const Text('Abmelden')),
        if (_busy)
          Semantics(
            liveRegion: true,
            child: const Text('Auswahl wird geladen.'),
          )
        else if (orders == null) ...[
          if (_companies case final companies?) ...[
            Semantics(
              header: true,
              child: Text('Gesellschaft wählen', style: textStyle.titleLarge),
            ),
            if (companies.isEmpty)
              const Text('Keine freigegebene Gesellschaft.'),
            for (final company in companies)
              OutlinedButton(
                onPressed: () => _selectCompany(company),
                child: Text(company.name),
              ),
            OutlinedButton(
              onPressed: _loadTenants,
              child: const Text('Mandant neu wählen'),
            ),
          ] else if (_tenants case final page?) ...[
            Semantics(
              header: true,
              child: Text('Mandant wählen', style: textStyle.titleLarge),
            ),
            if (page.choices.isEmpty)
              const Text('Keine freigegebene Mandantenauswahl.'),
            for (final tenant in page.choices)
              OutlinedButton(
                onPressed: () => _loadCompanies(tenant),
                child: Text(tenant.name),
              ),
            if (page.next case final next?)
              OutlinedButton(
                onPressed: () => _loadTenants(after: next),
                child: const Text('Weitere Mandanten'),
              ),
            OutlinedButton(
              onPressed: _loadTenants,
              child: const Text('Mandanten neu laden'),
            ),
          ] else
            OutlinedButton(
              onPressed: _loadTenants,
              child: const Text('Mandanten laden'),
            ),
        ] else ...[
          OutlinedButton(
            onPressed: _loadTenants,
            child: const Text('Mandant / Gesellschaft wechseln'),
          ),
          OutlinedButton(
            onPressed: () {
              if (!_current(epoch, session) ||
                  !identical(_orders, orders) ||
                  !orders.isValid) {
                return;
              }
              setState(() {
                _epoch++;
                if (_showDevices) session.cancelFirstPreparation();
                _showDevices = !_showDevices;
              });
            },
            child: Text(_showDevices ? 'Eigene Aufträge' : 'Eigene Geräteprofile'),
          ),
        ],
      ],
    ];
    return Scaffold(
      body: SafeArea(
        child: Column(
          children: [
            CraftBar(
              title: 'CraftOS',
              onModeChange: widget.onModeChange,
              onBack: widget.onBack ?? () => Navigator.of(context).pop(),
            ),
            if (orders != null && _foreground && session != null) ...[
              Padding(
                padding: const EdgeInsets.all(CraftDesign.space4),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: children,
                ),
              ),
              Expanded(
                child: _showDevices
                    ? OwnDeviceProfilesPage(
                        key: ObjectKey(orders),
                        session: session,
                        onPrepared: () {
                          if (!_current(epoch, session) ||
                              !identical(_orders, orders)) {
                            return;
                          }
                          unawaited(_loadTenants());
                        },
                      )
                    : AssignedOrdersPage(session: orders),
              ),
            ] else
              Expanded(
                child: ListView(
                  padding: const EdgeInsets.all(CraftDesign.space4),
                  children: children,
                ),
              ),
          ],
        ),
      ),
    );
  }
}
