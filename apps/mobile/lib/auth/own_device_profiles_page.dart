import 'dart:async';

import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:material_ui/material_ui.dart';

import 'personal_session.dart';

/// Selecting a server row is always read-only. First registration requires
/// an empty first page, a separate preview and an explicit confirmation.
class OwnDeviceProfilesPage extends StatefulWidget {
  const OwnDeviceProfilesPage({required this.session, this.onPrepared, super.key});
  final PersonalOnlineSession session;
  final VoidCallback? onPrepared;

  @override
  State<OwnDeviceProfilesPage> createState() => _OwnDeviceProfilesPageState();
}

class _OwnDeviceProfilesPageState extends State<OwnDeviceProfilesPage> {
  late StreamSubscription<void> _selection;
  int _generation = 0;
  OwnDeviceProfilePage? _page;
  OrderRequest? _request;
  OrderRequest? _pageRequest;
  String? _chosenDevice;
  bool _busy = false;
  bool _failed = false;
  bool _closed = false;
  bool _preview = false;
  bool _registering = false;
  FirstRegistration? _result;

  @override
  void initState() {
    super.initState();
    _observeOwner();
  }

  @override
  void didUpdateWidget(covariant OwnDeviceProfilesPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (identical(widget.session, oldWidget.session)) return;
    _cancel();
    unawaited(_selection.cancel());
    _observeOwner();
  }

  void _observeOwner() {
    final owner = widget.session;
    _closed = !owner.isValid;
    _selection = owner.selectionChanges.listen((_) {
      if (!mounted || !identical(owner, widget.session)) return;
      setState(() {
        _cancel();
        _closed = true;
      });
    });
  }

  void _cancel() {
    _generation++;
    _preview = false;
    _registering = false;
    _result = null;
    _request?.cancel();
    _pageRequest?.cancel();
    _request = null;
    _pageRequest = null;
    _page = null;
    _chosenDevice = null;
    _busy = false;
    _failed = false;
  }

  @override
  void dispose() {
    _cancel();
    unawaited(_selection.cancel());
    super.dispose();
  }

  Future<void> _load({bool next = false}) async {
    if (_closed || _busy || !widget.session.isValid) return;
    final previous = next ? _page : null;
    if (next && previous?.hasNext != true) return;
    final request = OrderRequest();
    _request = request;
    setState(() {
      // Invalidate callbacks immediately. The old page has to remain
      // current just long enough for the transport to verify its cursor.
      _generation++;
      _busy = true;
      _preview = false;
      _result = null;
      _failed = false;
      _chosenDevice = null;
    });
    try {
      final result = await widget.session.ownDeviceProfiles(
        previous: previous,
        cancellation: request,
      );
      if (!mounted || !identical(_request, request) || !result.isCurrent) {
        request.cancel();
        return;
      }
      setState(() {
        _pageRequest?.cancel();
        _pageRequest = request;
        _page = result;
        _busy = false;
      });
    } catch (_) {
      if (mounted && identical(_request, request)) {
        widget.session.cancelFirstPreparation();
        setState(() {
          _pageRequest?.cancel();
          _pageRequest = null;
          _page = null;
          _busy = false;
          _failed = true;
        });
      }
    } finally {
      if (identical(_request, request)) _request = null;
    }
  }

  Future<void> _prepare(OwnDeviceProfilePage page) async {
    if (!_preview || _busy || !page.canRegisterFirst) return;
    final generation = ++_generation;
    setState(() {
      _preview = false;
      _busy = true;
    });
    final ready = await page.prepareFirstRegistration();
    if (!mounted || generation != _generation) return;
    setState(() {
      _busy = false;
      if (!ready && page.isCurrent) _result = FirstRegistration.notSent;
    });
    if (ready && page.isCurrent) widget.onPrepared?.call();
  }

  Future<void> _confirm(OwnDeviceProfilePage page) async {
    if (_busy || !page.canFinishFirst) return;
    final generation = ++_generation;
    setState(() {
      _preview = false;
      _busy = true;
      _registering = true;
    });
    final result = await page.confirmFirstRegistration();
    if (!mounted || generation != _generation) return;
    setState(() {
      _busy = false;
      _registering = false;
      if (page.isCurrent) _result = result;
    });
  }

  String _state(String state) => switch (state) {
    'active' => 'Beim Laden serverseitig aktiv',
    'expired' => 'Beim Laden abgelaufen',
    'reauthorization-required' => 'Beim Laden erneute Freigabe erforderlich',
    _ => 'Beim Laden widerrufen',
  };

  @override
  Widget build(BuildContext context) {
    final page = _page;
    final generation = _generation;
    VoidCallback? current(VoidCallback action) {
      if (_busy || _closed) return null;
      return () {
        if (!mounted || _busy || _closed || generation != _generation ||
            !identical(_page, page) || !widget.session.isValid ||
            page?.isCurrent == false) {
          return;
        }
        action();
      };
    }

    return ListView(
      padding: const EdgeInsets.all(CraftDesign.space4),
      children: [
        Semantics(
          header: true,
          child: Text('Eigene Geräteprofile',
              style: Theme.of(context).textTheme.titleLarge),
        ),
        if (_result != FirstRegistration.confirmed || page?.isCurrent != true)
          const Text('Die Liste zeigt die zuletzt vom Server geladenen Angaben. '
              'Die Registrierung auf diesem Gerät bleibt hier unbestätigt. '
              'Auch ein aktives Profil belegt weder einen lokalen Schlüssel '
              'noch eine gültige Offline-Freigabe.'),
        if (_closed)
          const Text('Geräteauswahl geschlossen.')
        else ...[
          if (widget.session.awaitingFirstCheck && page == null)
            const Text('Gesellschaft erneut gewählt. Bitte den Serverstand laden, '
                'um die Erstregistrierung zu prüfen.'),
          OutlinedButton(
            onPressed: current(() => _load()),
            child: const Text('Geräteprofile laden'),
          ),
          if (_registering)
            Semantics(liveRegion: true, child: const Text('Registrierung läuft.'))
          else if (_busy && _request == null)
            Semantics(liveRegion: true, child: const Text('Gerätecode wird geprüft.'))
          else if (_busy)
            Semantics(liveRegion: true, child: const Text('Profile werden geladen.'))
          else if (_failed)
            Semantics(liveRegion: true, child: const Text('Geräteprofile nicht verfügbar.'))
          else if (page != null && page.isCurrent) ...[
            if (page.observedAt case final observed?)
              Text('Serverstand (UTC): ${observed.toIso8601String()}'),
            if (_result case final result?)
              Semantics(
                liveRegion: true,
                child: Text(switch (result) {
                  FirstRegistration.notSent =>
                    'Keine neue Registrierungsanfrage versendet.',
                  FirstRegistration.unconfirmed =>
                    'Ausgang der Anfrage unbestätigt. Keine automatische Wiederholung.',
                  FirstRegistration.confirmed =>
                    'Bei der Einrichtung wurde die Registrierung auf diesem Gerät bestätigt.',
                }),
              )
            else if (page.count == 0) ...[
              const Text('Beim Laden keine Geräteprofile vorhanden.'),
              if (page.canRegisterFirst && !_preview)
                OutlinedButton(
                  onPressed: current(() => setState(() {
                    _generation++;
                    _preview = true;
                  })),
                  child: const Text('Dieses Gerät registrieren'),
                ),
              if (_preview && page.canRegisterFirst) ...[
                const Text('Zuerst den Gerätecode bestätigen. Es wird noch nichts '
                    'registriert. Danach denselben Mandanten und dieselbe Gesellschaft '
                    'erneut wählen und die Geräteprofile laden. Die Bestätigung '
                    'gilt nur kurz. Bei Ablauf wird nichts gesendet.'),
                OutlinedButton(
                  onPressed: current(() => setState(() {
                    _generation++;
                    _preview = false;
                  })),
                  child: const Text('Abbrechen'),
                ),
                OutlinedButton(
                  onPressed: current(() => _prepare(page)),
                  child: const Text('Gerätecode bestätigen'),
                ),
              ],
              if (page.canFinishFirst) ...[
                const Text('Jetzt dieses Gerät für die erneut gewählte Gesellschaft '
                    'registrieren? Vor dem Versand wird der Versuch geschützt '
                    'gespeichert. Bei unklarem Ausgang bleibt ein zweiter Versuch gesperrt.'),
                OutlinedButton(
                  onPressed: current(() {
                    widget.session.cancelFirstPreparation();
                    setState(() {
                      _generation++;
                      _result = FirstRegistration.notSent;
                    });
                  }),
                  child: const Text('Abbrechen'),
                ),
                OutlinedButton(
                  onPressed: current(() => _confirm(page)),
                  child: const Text('Erstregistrierung bestätigen'),
                ),
              ],
            ],
            for (var index = 0; index < page.count; index++)
              if (page.displayAt(index) case final row?) ...[
                Semantics(
                  selected: _chosenDevice == row.device,
                  child: OutlinedButton(
                    onPressed: current(() {
                      setState(() => _chosenDevice = row.device);
                    }),
                    child: Text('${row.device}\n${_state(row.state)}'
                        '${row.expires == null ? '' : '\nGemeldeter Ablauf (UTC): ${row.expires!.toIso8601String()}'}'),
                  ),
                ),
                if (_chosenDevice == row.device) ...[
                  Semantics(
                    liveRegion: true,
                    child: Text(
                      'Ausgewählt: ${row.device}. Lokaler Schlüssel nicht geprüft. '
                      'Die Auswahl erteilt keine Offline-Freigabe.',
                    ),
                  ),
                  OutlinedButton(
                    onPressed: current(() {
                      if (_chosenDevice == row.device) {
                        setState(() => _chosenDevice = null);
                      }
                    }),
                    child: const Text('Auswahl aufheben'),
                  ),
                ],
              ],
            if (page.hasNext)
              OutlinedButton(
                onPressed: current(() => _load(next: true)),
                child: const Text('Weitere Geräteprofile'),
              ),
          ],
        ],
      ],
    );
  }
}
