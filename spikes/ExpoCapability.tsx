import { StyleSheet, Text, View } from 'react-native';

export default function App() {
  const runtime = globalThis as typeof globalThis & { WebTransport?: unknown };
  return (
    <View style={styles.screen}>
      <Text style={styles.title}>Transport capability spike</Text>
      <Text style={styles.result}>WebTransport: {typeof runtime.WebTransport}</Text>
      <Text style={styles.result}>WebSocket: {typeof globalThis.WebSocket}</Text>
      <Text style={styles.result}>Fetch: {typeof globalThis.fetch}</Text>
    </View>
  );
}
const styles = StyleSheet.create({
  screen: { flex: 1, justifyContent: 'center', alignItems: 'center', gap: 12 },
  title: { fontSize: 22, fontWeight: 'bold' },
  result: { fontSize: 18 },
});
