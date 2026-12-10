fn main() {
    println!("cargo:rerun-if-changed=app.manifest");
    println!("cargo:rerun-if-changed=../DynamicIslandWin.ico");

    let mut res = winresource::WindowsResource::new();
    if std::path::Path::new("../DynamicIslandWin.ico").exists() {
        res.set_icon("../DynamicIslandWin.ico");
    }
    res.set_manifest_file("app.manifest");
    res.set("ProductName", "Dynamic Island for Windows");
    res.set("FileDescription", "Dynamic Island for Windows (Native Rust)");
    res.set("FileVersion", "4.0.0.0");
    res.set("ProductVersion", "4.0.0.0");
    if let Err(e) = res.compile() {
        println!("cargo:warning=winresource compile failed: {}", e);
    }
}
