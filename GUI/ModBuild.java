// Local test fixture. Simulates an IDE build using the same Java as the game.
public class ModBuild {
    public static void main(String[] args) throws Exception {
        // Signal readiness before blocking so the test can inspect a live JVM without a timing guess.
        System.out.println("ready");
        System.in.read();
    }
}
