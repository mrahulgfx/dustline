//! Gives the program its icon.
fn main() {
    println!("cargo:rerun-if-changed=art/brand/dustline.res");
    if std::env::var("CARGO_CFG_TARGET_ENV").as_deref() == Ok("msvc") {
        println!("cargo:rustc-link-arg-bins={}/art/brand/dustline.res", std::env::var("CARGO_MANIFEST_DIR").unwrap());
    }
}
