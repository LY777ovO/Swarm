// Minimal AppKit host. Dynamically load the system frameworks so the same source
// builds with Zig's macOS libc stubs and with Xcode's clang.
#include <unistd.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>
#include <signal.h>
#include <dlfcn.h>
#include <poll.h>
#include <mach-o/dyld.h>
#include <limits.h>
#include <spawn.h>
extern char **environ;
#include <sys/wait.h>
typedef void *Obj;
typedef long I;
typedef struct { double x,y,w,h; } Rect;
static Obj (*cls)(const char*),(*sel)(const char*);
static void *msg;
#define SEND(type,obj,method,...) ((Obj(*)(Obj,Obj,type))msg)(obj,sel(method),__VA_ARGS__)
#define get(obj,m) ((Obj(*)(Obj,Obj))msg)(obj,sel(m))
#define put(obj,m,v) SEND(Obj,obj,m,v)
#define num(obj,m,v) SEND(I,obj,m,(I)(v))
static Obj str(const char *s){return SEND(const char*,cls("NSString"),"stringWithUTF8String:",s);}
static signed char closing(Obj self,Obj selector,Obj sender){return 1;}
static int child=-1;
static int spawn_node(int *fd,char **args){
 posix_spawn_file_actions_t actions;
 posix_spawn_file_actions_init(&actions);
 posix_spawn_file_actions_adddup2(&actions,fd[1],STDOUT_FILENO);
 posix_spawn_file_actions_addclose(&actions,fd[0]);posix_spawn_file_actions_addclose(&actions,fd[1]);
 int error=posix_spawnp(&child,"node",&actions,NULL,args,environ);
 posix_spawn_file_actions_destroy(&actions);if(error)child=-1;return error;
}
static void cleanup(void){if(child>0){kill(child,SIGTERM);waitpid(child,0,0);child=-1;}}
static void warn(void){
 Obj box=get(cls("NSAlert"),"new");
 put(box,"setMessageText:",str("MergeBees could not start"));
 put(box,"setInformativeText:",str("Install Node.js 24+, Git and Codex CLI. Check ~/Library/Application Support/Swarm and restart."));
 get(box,"runModal");
}
static void item(Obj menu,const char *name,const char *op,const char *key){
 ((Obj(*)(Obj,Obj,Obj,Obj,Obj))msg)(menu,sel("addItemWithTitle:action:keyEquivalent:"),str(name),sel(op),str(key));
}
int main(){
 void *rt=dlopen("/usr/lib/libobjc.A.dylib",RTLD_NOW);
 if(!rt||!dlopen("/System/Library/Frameworks/AppKit.framework/AppKit",RTLD_NOW)||!dlopen("/System/Library/Frameworks/WebKit.framework/WebKit",RTLD_NOW))return 1;
 cls=dlsym(rt,"objc_getClass");sel=dlsym(rt,"sel_registerName");msg=dlsym(rt,"objc_msgSend");
 Obj pool=get(cls("NSAutoreleasePool"),"new");
 Obj app=get(cls("NSApplication"),"sharedApplication");
 num(app,"setActivationPolicy:",0);
 Obj (*allocate)(Obj,const char*,size_t)=dlsym(rt,"objc_allocateClassPair");
 void (*reg)(Obj)=dlsym(rt,"objc_registerClassPair");
 int (*add)(Obj,Obj,void*,const char*)=dlsym(rt,"class_addMethod");
 Obj klass=allocate(cls("NSObject"),"SwarmAppDelegate",0);
 add(klass,sel("applicationShouldTerminateAfterLastWindowClosed:"),(void*)closing,"c@:@");reg(klass);
 Obj delegate=get(klass,"new");put(app,"setDelegate:",delegate);
 Obj bar=get(cls("NSMenu"),"new");
 for(int i=0;i<2;i++){
   Obj root=get(cls("NSMenuItem"),"new"),menu=get(cls("NSMenu"),"new");
   put(menu,"setTitle:",str(i?"Edit":"MergeBees"));put(bar,"addItem:",root);put(root,"setSubmenu:",menu);
   if(!i)item(menu,"Quit MergeBees","terminate:","q");
   else{item(menu,"Cut","cut:","x");item(menu,"Copy","copy:","c");item(menu,"Paste","paste:","v");item(menu,"Select All","selectAll:","a");item(menu,"Undo","undo:","z");}
 }
 put(app,"setMainMenu:",bar);
 char exe[PATH_MAX],real[PATH_MAX],env[8192],line[512]={0};uint32_t size=sizeof(exe);
 if(_NSGetExecutablePath(exe,&size)||!realpath(exe,real))return 2;
 *strrchr(real,'/')=0;
 if(chdir(real)||chdir("../Resources"))return 3;
 snprintf(env,sizeof(env),"/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:%s/.local/bin:%s/.npm-global/bin",getenv("HOME"),getenv("HOME"));
 setenv("PATH",env,1);
 int fd[2];if(pipe(fd))return 4;
 char *args[]={"node","mac/server.mjs",NULL};

 if(spawn_node(fd,args)){warn();return 5;}
 atexit(cleanup);close(fd[1]);
 struct pollfd wait={fd[0],POLLIN,0};
 if(poll(&wait,1,15000)<=0 || read(fd[0],line,sizeof(line)-1)<1 || strncmp(line,"http://127.0.0.1:",17)){warn();return 6;}
 close(fd[0]);line[strcspn(line,"\r\n")]=0;
 Rect frame={0,0,1040,670};
 Obj window=((Obj(*)(Obj,Obj,Rect,I,I,signed char))msg)(get(cls("NSWindow"),"alloc"),sel("initWithContentRect:styleMask:backing:defer:"),frame,15,2,0);
 put(window,"setTitle:",str("MergeBees"));
 Obj web=((Obj(*)(Obj,Obj,Rect,Obj))msg)(get(cls("WKWebView"),"alloc"),sel("initWithFrame:configuration:"),frame,get(cls("WKWebViewConfiguration"),"new"));
 num(web,"setAutoresizingMask:",18);put(window,"setContentView:",web);
 Obj url=put(cls("NSURL"),"URLWithString:",str(line));
 put(web,"loadRequest:",put(cls("NSURLRequest"),"requestWithURL:",url));
 get(window,"center");put(window,"makeKeyAndOrderFront:",NULL);num(app,"activateIgnoringOtherApps:",1);get(app,"run");get(pool,"drain");return 0;
}
