use std::io::{Read, Write};
use std::net::TcpListener;

use serde_json::json;

use super::dav::{self, Server};
use super::{is_drive, login, read_accounts};

const LISTING: &str = r#"<?xml version="1.0"?>
<d:multistatus xmlns:d="DAV:" xmlns:oc="http://owncloud.org/ns">
 <d:response><d:href>/nc/remote.php/dav/files/an%20na/Foto/</d:href>
  <d:propstat><d:prop><d:resourcetype><d:collection/></d:resourcetype><d:quota-used-bytes>1000</d:quota-used-bytes><d:quota-available-bytes>-3</d:quota-available-bytes></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat>
 </d:response>
 <d:response><d:href>/nc/remote.php/dav/files/an%20na/Foto/Mare%20e%20sole.jpg</d:href>
  <d:propstat><d:prop><d:getlastmodified>Wed, 16 Dec 2026 10:00:00 GMT</d:getlastmodified><d:getcontentlength>2048</d:getcontentlength><d:getcontenttype>image/jpeg</d:getcontenttype><d:resourcetype/></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat>
  <d:propstat><d:prop><d:quota-used-bytes/></d:prop><d:status>HTTP/1.1 404 Not Found</d:status></d:propstat>
 </d:response>
 <d:response><d:href>/nc/remote.php/dav/files/an%20na/Foto/Viaggi/</d:href>
  <d:propstat><d:prop><d:resourcetype><d:collection/></d:resourcetype><oc:size>5000</oc:size></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat>
 </d:response>
</d:multistatus>"#;

#[test]
fn a_listing_gives_the_folder_contents_and_its_quota() {
    let (items, quota) = dav::parse_listing(LISTING, "/remote.php/dav/files/", "Foto");
    assert_eq!(items.len(), 2);
    let photo = &items[0];
    assert_eq!(photo.path, "Foto/Mare e sole.jpg");
    assert!(!photo.folder && photo.size == 2048 && photo.modified > 0);
    assert!(items[1].folder && items[1].size == 5000);
    assert_eq!(quota.used, Some(1000));
    assert_eq!(quota.available, None, "a negative quota is unlimited");
}

#[test]
fn paths_never_leave_the_users_files() {
    assert_eq!(dav::clean("/A//b/./c.txt").as_deref(), Ok("A/b/c.txt"));
    assert!(dav::clean("A/../../etc").is_err());
    assert_eq!(dav::encode_path("Foto/Mare e sole#1.jpg"), "Foto/Mare%20e%20sole%231.jpg");
    assert_eq!(dav::decode(&dav::encode_path("Città/è.txt")), "Città/è.txt");
}

#[test]
fn server_addresses_are_https_unless_on_this_computer() {
    assert_eq!(dav::server_address("cloud.example.com/").as_deref(), Ok("https://cloud.example.com"));
    assert_eq!(dav::server_address("https://example.com/nc/index.php/login").as_deref(), Ok("https://example.com/nc"));
    assert!(dav::server_address("http://example.com").is_err());
    assert!(dav::server_address("http://127.0.0.1:8080").is_ok());
    assert!(dav::server_address("  ").is_err());
}

#[test]
fn the_sign_in_answers_are_read_and_junk_refused() {
    let s = login::parse_started(br#"{"poll":{"token":"t","endpoint":"https://c.example/login/v2/poll"},"login":"https://c.example/login/v2/flow/x"}"#);
    assert_eq!(s.map(|s| s.token), Some("t".to_string()));
    let d = login::parse_done(br#"{"server":"https://c.example/","loginName":"anna","appPassword":"p"}"#);
    assert_eq!(d.map(|d| (d.server, d.user)), Some(("https://c.example".to_string(), "anna".to_string())));
    assert!(login::parse_started(b"<html>").is_none());
    assert!(login::parse_done(br#"{"server":1}"#).is_none());
}

#[test]
fn a_poll_address_on_another_server_is_refused() {
    let s = login::Started { login_url: "https://c.example/login".into(), endpoint: "https://elsewhere.example/poll".into(), token: "t".into() };
    assert!(login::finish(&s).is_err());
}

#[test]
fn only_drive_requests_go_to_drive() {
    assert!(is_drive(r#"{"id":1,"method":"drive.list","params":{}}"#));
    assert!(!is_drive(r#"{"id":1,"method":"state"}"#));
    assert!(!is_drive("not json"));
}

#[test]
fn a_damaged_accounts_file_lists_none() {
    assert!(read_accounts(b"{oops").is_empty());
    let kept = read_accounts(json!({"accounts": [{"id": "nc:a@h", "server": "https://h", "user": "a"}, {"id": 3}]}).to_string().as_bytes());
    assert_eq!(kept.len(), 1);
}

/// A server on this computer answering one request with `status` and `body`: what it was asked.
fn serve_once(status: &str, body: &'static str) -> (String, std::thread::JoinHandle<String>) {
    let listener = TcpListener::bind("127.0.0.1:0").unwrap_or_else(|e| panic!("{e}"));
    let port = listener.local_addr().map(|a| a.port()).unwrap_or_default();
    let status = status.to_string();
    let handle = std::thread::spawn(move || {
        let Ok((mut sock, _)) = listener.accept() else { return String::new() };
        let mut got = Vec::new();
        let mut buf = [0u8; 4096];
        // The head and the PROPFIND's small body.
        while let Ok(n) = sock.read(&mut buf) {
            got.extend_from_slice(&buf[..n]);
            let text = String::from_utf8_lossy(&got);
            if n == 0 || (text.contains("\r\n\r\n") && (text.contains("</d:propfind>") || !text.contains("PROPFIND"))) {
                break;
            }
        }
        let _ = write!(sock, "HTTP/1.1 {status}\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{body}", body.len());
        String::from_utf8_lossy(&got).into_owned()
    });
    (format!("http://127.0.0.1:{port}"), handle)
}

#[test]
fn a_folder_is_listed_from_the_server_with_the_app_password() {
    let (base, asked) = serve_once("207 Multi-Status", LISTING);
    let server = Server { base: format!("{base}/nc"), user: "an na".into(), password: "app-pw".into() };
    let (items, _) = server.list("Foto").unwrap_or_else(|e| panic!("{e}"));
    assert_eq!(items.len(), 2);
    let request = asked.join().unwrap_or_default();
    assert!(request.starts_with("PROPFIND /nc/remote.php/dav/files/an%20na/Foto "), "{request}");
    assert!(request.contains("Depth: 1") && request.contains("Authorization: Basic "), "{request}");
}

#[test]
fn a_refused_sign_in_says_to_add_the_account_again() {
    let (base, _asked) = serve_once("401 Unauthorized", "");
    let server = Server { base, user: "a".into(), password: "old".into() };
    let e = server.list("").err().unwrap_or_default();
    assert!(e.contains("aggiungilo di nuovo"), "{e}");
}
