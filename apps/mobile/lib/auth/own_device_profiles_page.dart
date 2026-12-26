import 'dart:async';

import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:material_ui/material_ui.dart';

import 'personal_session.dart';

/// Explicit online directory observation only. Selecting a server row does
/// not verify its native key or its original local issuing session.
class OwnDeviceProfilesPage extends StatefulWidget {
  const OwnDeviceProfilesPage({required this.session, super.key});
  final PersonalOnlineSession session;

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
        const Text('Die Liste zeigt nur eine frühere Serverbeobachtung. '
            'Der aktuelle Status kann sich geändert haben. '
            'Sie bestätigt nicht, dass dieses Gerät den passenden lokalen '
            'Schlüssel oder eine gültige Offline-Freigabe besitzt.'),
        if (_closed)
          const Text('Geräteauswahl geschlossen.')
        else ...[
          OutlinedButton(
            onPressed: current(() => _load()),
            child: const Text('Geräteprofile laden'),
          ),
          if (_busy)
            Semantics(liveRegion: true, child: const Text('Profile werden geladen.'))
          else if (_failed)
            Semantics(liveRegion: true, child: const Text('Geräteprofile nicht verfügbar.'))
          else if (page != null && page.isCurrent) ...[
            if (page.observedAt case final observed?)
              Text('Serverstand (UTC): ${observed.toIso8601String()}'),
            if (page.count == 0) const Text('Beim Laden keine Geräteprofile vorhanden.'),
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
                      'Keine Offline-Freigabe erteilt.',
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
