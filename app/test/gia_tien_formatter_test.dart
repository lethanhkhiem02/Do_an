import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';
import 'package:do_an_chuyen_nganh/core/formatting.dart';

TextEditingValue _gao(String ganVao, int viTriConTro) => TextEditingValue(
      text: ganVao,
      selection: TextSelection.collapsed(offset: viTriConTro),
      composing: TextRange.empty,
    );

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  final formatter = GiaTienFormatter();

  tearDown(() => Intl.defaultLocale = 'vi_VN');

  test('tiếng Việt: tự chèn dấu chấm hàng nghìn và chặn chữ khác', () {
    Intl.defaultLocale = 'vi_VN';
    expect(formatter.formatEditUpdate(TextEditingValue.empty, _gao('2500000', 7)).text,
        '2.500.000');
    expect(formatter.formatEditUpdate(TextEditingValue.empty, _gao('  2.999.000đ ', 11)).text,
        '2.999.000');
    expect(formatter.formatEditUpdate(TextEditingValue.empty, _gao('abc', 3)).text, '');
    expect(formatter.formatEditUpdate(TextEditingValue.empty, _gao('999', 3)).text, '999');
  });

  test('tiếng Anh: dùng dấu phẩy ngăn cách', () {
    Intl.defaultLocale = 'en_US';
    expect(formatter.formatEditUpdate(TextEditingValue.empty, _gao('2500000', 7)).text,
        '2,500,000');
  });

  test('gõ ở giữa chuỗi không làm con trỏ nhảy về cuối', () {
    Intl.defaultLocale = 'vi_VN';
    // Đang giữ "2.500.000", con trỏ sau dấu chấm đầu rồi chèn số 9.
    final ketQua = formatter.formatEditUpdate(
      _gao('2.500.000', 2),
      _gao('2.9500.000', 3),
    );
    expect(ketQua.text, '29.500.000');
    expect(ketQua.selection.baseOffset, 2);
  });

  test('dinhDangTienNguyen dùng cùng dấu phân cách với formatter', () {
    Intl.defaultLocale = 'vi_VN';
    expect(dinhDangTienNguyen(2500000), '2.500.000');
    expect(dinhDangTienNguyen(999), '999');
    Intl.defaultLocale = 'en_US';
    expect(dinhDangTienNguyen(2500000), '2,500,000');
  });

  test('soMet: ô kích thước hiểu cả dấu chấm lẫn dấu phẩy thập phân', () {
    expect(soMet('5.5'), 5.5);
    expect(soMet('5,5'), 5.5);
    expect(soMet(' 12 '), 12);
    expect(soMet('1.2.3'), isNull);
    expect(soMet(''), isNull);
    expect(soMet('abcd'), isNull);
  });
}
