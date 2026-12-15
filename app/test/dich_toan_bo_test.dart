import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';
import 'package:do_an_chuyen_nganh/core/dich.dart';

/// Lần quét toàn bộ `lib/` tìm chuỗi `context.t('...')` chưa có bản EN.
/// Test hợp đồng chỉ soi ba file nên các màn ởghep/admin vẫn lọt 95 nhãn;
/// test này chặn tái phát trên phạm vi cả app.
void main() {
  test('mọi nhãn tiếng Việt trong lib/ đều có bản dịch EN', () {
    Intl.defaultLocale = 'en_US';

    final cacFile = Directory('lib')
        .listSync(recursive: true)
        .whereType<File>()
        .where((f) => f.path.endsWith('.dart'))
        .toList();

    final regex = RegExp(r"(?:context\.t|x|d)\(\s*'([^']+)'");
    final coDauTiengViet = RegExp(
      '[àáảãạăắằẳẵặâấầẩẫậèéẻẽẹêếềểễệìíỉĩịòóỏõọôốồổỗộơớờởỡợùúủũụưứừửữựỳýỷỹỵđ]',
      caseSensitive: false,
    );

    final thieu = <String>{};
    var daQuet = 0;

    for (final file in cacFile) {
      // Nối các chuỗi liền nhau ('a' 'b') thành một chuỗi trước khi bắt key.
      final noiDung = file.readAsStringSync().replaceAllMapped(
        RegExp(r"'\s*\n\s*'"),
        (_) => '',
      );
      for (final chuTho in regex.allMatches(noiDung).map((m) => m.group(1)!)) {
        final k = chuTho.replaceAll(r'\n', '\n').replaceAll(r"\'", "'");
        // Bỏ qua nhãn không phải tiếng Việt có dấu ("kWh", "m³", "Email:") —
        // những chuỗi đó hiển thị y hệt ở cả hai ngôn ngữ.
        if (!coDauTiengViet.hasMatch(k)) continue;
        daQuet++;
        if (x(k) == k) thieu.add('${file.path}: $k');
      }
    }

    // ignore: avoid_print
    print(
      'Đã quét ${cacFile.length} file, $daQuet nhãn có dấu, thiếu: ${thieu.length}',
    );
    for (final t in thieu) {
      // ignore: avoid_print
      print('  THIEU $t');
    }

    expect(
      daQuet,
      greaterThan(500),
      reason: 'Regex không đọc đủ nhãn từ nguồn',
    );
    expect(thieu, isEmpty, reason: 'Thiếu bản dịch EN:\n$thieu');
  });
}
