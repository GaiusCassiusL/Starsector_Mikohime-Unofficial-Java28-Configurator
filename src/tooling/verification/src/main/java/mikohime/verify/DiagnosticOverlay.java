package mikohime.verify;

import java.nio.file.*;
import java.util.jar.JarFile;
import org.objectweb.asm.*;
import org.objectweb.asm.tree.*;
import static org.objectweb.asm.Opcodes.*;

/** Build optional instrumented copies only. No changes to the normal LWJGL jar. */
public final class DiagnosticOverlay {
    public static void main(String[] args) throws Exception {
        try (var jar = new JarFile(args[0])) {
            // Keep the hook set narrow. Only these classes feed audio, display and platform
            // window events into the optional diagnostic variant of LWJGL.
            for (String path : new String[]{"org/lwjgl/openal/AL10.class","org/lwjgl/opengl/Display.class",
                    "org/lwjgl/opengl/WindowsDisplay.class","org/lwjgl/opengl/LinuxDisplay.class"}) {
                var type = new ClassNode();
                try (var in = jar.getInputStream(jar.getJarEntry(path))) {
                    new ClassReader(in).accept(type, 0);
                }
                int count = 0;
                for (var method : type.methods) {
                    for (var ins : method.instructions.toArray()) {
                        if(ins instanceof MethodInsnNode call && call.owner.equals(type.name)
                                && call.name.matches("nUpdate|processEvents|nSetNativeCursor|nDefineCursor")) {
                            String owner="mikohime/diagnostics/Telemetry";
                            String event="L"+owner+"$Window;";
                            int slot=method.maxLocals++;
                            var begin=new InsnList();
                            begin.add(new LdcInsnNode(call.name));
                            begin.add(new MethodInsnNode(INVOKESTATIC,owner,"beginWindow","(Ljava/lang/String;)"+event,false));
                            begin.add(new VarInsnNode(ASTORE,slot));
                            method.instructions.insertBefore(ins,begin);
                            var end=new InsnList();
                            end.add(new VarInsnNode(ALOAD,slot));
                            end.add(new MethodInsnNode(INVOKESTATIC,owner,"endWindow","("+event+")V",false));
                            method.instructions.insert(ins,end);
                            count++;
                            continue;
                        }
                        if (ins.getOpcode() != RETURN && ins.getOpcode() != IRETURN) continue;
                        var code = new InsnList();
                        String name = method.name;
                        String desc = method.desc;
                        if (name.equals("swapBuffers")) {
                            name = "frame";
                        } else if (name.equals("alBufferData")) {
                            code.add(new VarInsnNode(ILOAD, 0));
                            code.add(new VarInsnNode(ALOAD, 2));
                            code.add(new LdcInsnNode(desc.contains("IntBuffer") ? 4 : desc.contains("ShortBuffer") ? 2 : 1));
                            desc = "(ILjava/nio/Buffer;I)V";
                        } else if (name.matches("al(Gen|Delete)(Buffers|Sources)|alSource(Queue|Unqueue)Buffers|alSourcei")) {
                            if (ins.getOpcode() == IRETURN) {
                                code.add(new InsnNode(DUP));
                                if (desc.equals("(I)I")) {
                                    code.add(new VarInsnNode(ILOAD, 0));
                                    code.add(new InsnNode(SWAP));
                                    desc = "(II)V";
                                } else desc = "(I)V";
                            } else {
                                int slot = 0;
                                for (var arg : Type.getArgumentTypes(desc))
                                    code.add(new VarInsnNode(arg.getOpcode(ILOAD),slot++));
                            }
                        } else continue;
                        code.add(new MethodInsnNode(INVOKESTATIC,"mikohime/diagnostics/Telemetry",name,desc,false));
                        method.instructions.insertBefore(ins,code);
                        count++;
                    }
                }
                if (count != (path.contains("AL10") ? 16 : path.contains("WindowsDisplay") ? 4 : path.contains("LinuxDisplay") ? 2 : 1))
                    throw new IllegalStateException("Unexpected probe count " + path + ": " + count);
                var writer = new ClassWriter(ClassWriter.COMPUTE_MAXS);
                type.accept(writer);
                var out = Path.of(args[1],path);
                Files.createDirectories(out.getParent());
                Files.write(out,writer.toByteArray());
            }
        }
    }
}
