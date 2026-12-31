package mikohime.runtime;

import org.apache.logging.log4j.LogManager;
import org.apache.logging.log4j.core.async.AsyncLoggerContext;
import org.apache.logging.log4j.core.async.BasicAsyncLoggerContextSelector;
import org.apache.logging.log4j.core.impl.Log4jContextFactory;
import org.apache.logging.log4j.plugins.di.DI;

/** Install the selector explicitly: the bundled alpha ignores Log4jContextSelector. */
public final class Logging {
    public static void premain(String options) {
        var original = LogManager.getFactory();
        try {
            Class.forName("com.lmax.disruptor.SequenceReportingEventHandler");
            var injector = DI.createInjector();
            injector.init();
            // One context for the game and its mod class loaders, including shutdown.
            var factory = new Log4jContextFactory(new BasicAsyncLoggerContextSelector(injector));
            LogManager.setFactory(factory);
            if (!(LogManager.getContext(false) instanceof AsyncLoggerContext context)
                    || !context.isStarted()) {
                throw new IllegalStateException("Async context did not start");
            }
            System.err.println("Mikohime: asynchronous Log4j context started");
        } catch (Exception | LinkageError failure) {
            // The game can still log synchronously. Restore the original factory even if the
            // failure happened after Log4j accepted the replacement.
            LogManager.setFactory(original);
            System.err.println("Mikohime: using synchronous logging after " + failure);
        }
    }
}
