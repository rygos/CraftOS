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
  late final StreamSubscription<void> _selection;
  OwnDeviceProfilePage? _page;
  OrderRequest? _request;
  OrderRequest? _pageRequest;
  int? _chosen;
  bool _busy = false;
  bool _failed = false;
  bool _closed = false;

  @override
  void initState() {
    super.initState();
    _selection = widget.session.selectionChanges.listen((_) {
      _cancel();
      if (mounted) {
        setState(() => _closed = true);
      }
    });
  }

  void _cancel() {
    _request?.cancel();
    _pageRequest?.cancel();
    _request = null;
    _pageRequest = null;
    _page = null;
    _chosen = null;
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
      _busy = true;
      _failed = false;
      _chosen = null;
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
    final chosen = _chosen;
    final selected = chosen == null ? null : page?.displayAt(chosen);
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
            onPressed: _busy ? null : () => _load(),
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
              if (page.displayAt(index) case final row?)
                OutlinedButton(
                  onPressed: () {
                    if (page.displayAt(index) != null) {
                      setState(() => _chosen = index);
                    }
                  },
                  child: Text('${row.device}\n${_state(row.state)}'
                      '${row.expires == null ? '' : '\nGemeldeter Ablauf (UTC): ${row.expires!.toIso8601String()}'}'),
                ),
            if (selected != null)
              Semantics(
                liveRegion: true,
                child: Text('Ausgewählt: ${selected.device}. '
                    'Lokaler Schlüssel nicht geprüft; keine Offline-Freigabe erteilt.'),
              ),
            if (page.hasNext)
              OutlinedButton(
                onPressed: () => _load(next: true),
                child: const Text('Weitere Geräteprofile'),
              ),
          ],
        ],
      ],
    );
  }
}
