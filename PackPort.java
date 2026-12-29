import java.io.*;
import java.util.*;
import java.util.zip.*;
import java.nio.file.*;
import java.time.*;

// Restore reference entry order and timestamps after a local Gradle build.
class PackPort {
    static byte[] normalize(byte[] jar, BufferedReader layout) throws IOException {
        Map<String,byte[]> files = new HashMap<>();
        try (ZipInputStream input = new ZipInputStream(new ByteArrayInputStream(jar))) {
            ZipEntry entry;
            while ((entry = input.getNextEntry()) != null) {
                files.put(entry.getName(), input.readAllBytes());
            }
        }
        ByteArrayOutputStream result = new ByteArrayOutputStream();
        try (ZipOutputStream output = new ZipOutputStream(result)) {
            int count = Integer.parseInt(layout.readLine());
            for (int i = 0; i < count; i++) {
                String[] parts = layout.readLine().split(" ", 3);
                String name = parts[2];
                byte[] data = files.remove(name);
                if (data == null) throw new IOException("Missing " + name);
                if (parts[0].equals("nested")) data = normalize(data, layout);
                ZipEntry entry = new ZipEntry(name);
                if (parts[1].startsWith("@")) entry.setTime(Long.parseLong(parts[1].substring(1)));
                else entry.setTimeLocal(LocalDateTime.parse(parts[1]));
                output.putNextEntry(entry);
                output.write(data);
                output.closeEntry();
            }
        }
        if (!files.isEmpty()) throw new IOException("Unexpected entries: " + files.size());
        return result.toByteArray();
    }
    public static void main(String[] args) throws IOException {
        try (BufferedReader layout = Files.newBufferedReader(Path.of(args[1]))) {
            Files.write(Path.of(args[2]), normalize(Files.readAllBytes(Path.of(args[0])), layout));
        }
    }
}
