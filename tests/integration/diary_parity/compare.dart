import 'dart:io';

import '../../../apps/mobile/lib/diary/diary_preview.dart';

String otherOffset(String value) {
  final hour = value.substring(11, 13);
  if (hour != '22' && hour != '23') {
    throw StateError('Unexpected Berlin midnight: $value');
  }
  return value.replaceRange(11, 13, hour == '22' ? '23' : '22');
}

void reject(String date, String start, String end) {
  try {
    DiaryDayWindow(day: date, startUtc: start, endUtc: end);
  } on ArgumentError {
    return;
  }
  throw StateError('$date accepted incorrect bounds [$start, $end)');
}

// Build the adjacent UTC7 values from whole seconds. Never round the seventh digit.
DiaryUtcInstant adjacent(DiaryUtcInstant point, int direction) {
  final second = DateTime.parse(point.wire);
  final wire = direction == 1
      ? point.wire.replaceFirst('.0000000Z', '.0000001Z')
      : second
            .subtract(const Duration(seconds: 1))
            .toIso8601String()
            .replaceFirst('.000Z', '.9999999Z');
  final next = DiaryUtcInstant.tryParse(wire);
  if (next == null || next.ticks - point.ticks != BigInt.from(direction)) {
    throw StateError('UTC7 precision lost between ${point.wire} and $wire');
  }
  return next;
}

void main(List<String> args) {
  var count = 0;
  for (final line in File(args.single).readAsLinesSync()) {
    final [date, start, end] = line.split('|');
    final DiaryDayWindow window;
    try {
      window = DiaryDayWindow(day: date, startUtc: start, endUtc: end);
    } on ArgumentError {
      throw StateError('$date rejected C# bounds [$start, $end)');
    }
    final a = window.start;
    final b = window.end;
    if (window.day != date || a.wire != start || b.wire != end) {
      throw StateError('$date altered C# bounds [$start, $end)');
    }
    reject(date, otherOffset(start), end);
    reject(date, start, otherOffset(end));
    reject(date, otherOffset(start), otherOffset(end));

    final firstEnd = adjacent(a, 1);
    final lastStart = adjacent(b, -1);
    if (!window.contains(a, firstEnd) ||
        !window.contains(lastStart, b) ||
        !window.contains(a, b) ||
        window.contains(a, a) ||
        window.contains(b, b) ||
        window.contains(b, a) ||
        window.contains(adjacent(a, -1), b) ||
        window.contains(a, adjacent(b, 1))) {
      throw StateError(
        '$date half-open 100 ns interval mismatch [$start, $end)',
      );
    }
    reject(date, firstEnd.wire, end);
    reject(date, start, lastStart.wire);
    count++;
  }
  if (count != 73049) throw StateError('Expected 73049 dates, read $count');
  print(
    'Dart $count days, ${3 * count} offset negatives, '
    '${2 * count} one-tick boundary negatives, ${8 * count} interval checks',
  );
}
