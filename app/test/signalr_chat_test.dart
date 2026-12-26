import 'package:flutter_test/flutter_test.dart';
import 'package:do_an_chuyen_nganh/core/signalr_chat.dart';

void main() {
  group('SignalRChat message parsing', () {
    test('GlobalMessage.fromJson parses camelCase payload from ASP.NET Core SignalR', () {
      final msg = GlobalMessage.fromJson({
        'user': 'Chu Tro Test Demo',
        'type': 'text',
        'content': 'Xin chao cac ban',
        'time': '22:15',
      });

      expect(msg.user, 'Chu Tro Test Demo');
      expect(msg.type, 'text');
      expect(msg.content, 'Xin chao cac ban');
      expect(msg.time, '22:15');
    });

    test('GlobalMessage.fromJson still parses PascalCase payload', () {
      final msg = GlobalMessage.fromJson({
        'User': 'Sinh Vien Demo',
        'Type': 'image',
        'Content': '/uploads/chat-images/a.png',
        'Time': '22:16',
      });

      expect(msg.user, 'Sinh Vien Demo');
      expect(msg.type, 'image');
      expect(msg.content, '/uploads/chat-images/a.png');
      expect(msg.time, '22:16');
    });

    test('PrivateMessage.fromArgs parses sender, content, and time', () {
      final msg = PrivateMessage.fromArgs(['sender-1', 'được em', '22:20']);
      expect(msg.senderId, 'sender-1');
      expect(msg.content, 'được em');
      expect(msg.time, '22:20');
    });

    test('TypingState.fromArgs parses sender and flag', () {
      final typing = TypingState.fromArgs(['sender-1', true]);
      expect(typing.senderId, 'sender-1');
      expect(typing.isTyping, isTrue);

      final stopped = TypingState.fromArgs(['sender-1', false]);
      expect(stopped.isTyping, isFalse);
    });
  });
}
