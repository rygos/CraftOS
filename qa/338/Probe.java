import java.io.*;
import java.net.*;
import java.security.KeyStore;
import java.security.cert.CertificateFactory;
import java.security.cert.CertificateException;
import java.security.cert.CertPathValidatorException;
import javax.net.ssl.*;

public final class Probe {
  private static final String ENDPOINT="https://10.0.2.2:18444/probe";
  private static final String EXPECTED="craftos-synthetic-topology-only\n";
  private static boolean good=true;
  private static void evidence(String label, boolean ok) {
    System.out.println(label+"="+(ok?"pass":"fail"));
    good &= ok;
  }
  private static SSLContext trusted() throws Exception {
    KeyStore store=KeyStore.getInstance(KeyStore.getDefaultType());
    store.load(null,null);
    try(InputStream pem=new FileInputStream("/data/local/tmp/craftos-topology-ca.pem")) {
      store.setCertificateEntry("explicit-run-ca",CertificateFactory.getInstance("X.509").generateCertificate(pem));
    }
    TrustManagerFactory factory=TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm());
    factory.init(store);
    SSLContext context=SSLContext.getInstance("TLS");
    context.init(null,factory.getTrustManagers(),null);
    return context;
  }
  private static boolean request(SSLContext trust) throws Exception {
    HttpsURLConnection c=(HttpsURLConnection)new URL(ENDPOINT).openConnection(Proxy.NO_PROXY);
    if(trust!=null)c.setSSLSocketFactory(trust.getSocketFactory());
    c.setInstanceFollowRedirects(false);
    c.setConnectTimeout(2500); c.setReadTimeout(2500);
    try {
      if(c.getResponseCode()!=200)return false;
      ByteArrayOutputStream body=new ByteArrayOutputStream();
      try(InputStream in=c.getInputStream()) {
        for(int i=0;i<64;i++){int b=in.read();if(b==-1)break;body.write(b);}
      }
      return EXPECTED.equals(body.toString("UTF-8"));
    } finally { c.disconnect(); }
  }
  private static boolean certificateRejection(SSLHandshakeException error) {
    Throwable cause=error.getCause();
    for(int i=0;cause!=null&&i<12;i++,cause=cause.getCause()) {
      if(cause instanceof CertificateException || cause instanceof CertPathValidatorException)return true;
    }
    return false;
  }
  private static boolean closed(String host,int port) {
    try(Socket s=new Socket()){
      s.connect(new InetSocketAddress(host,port),1200);
      return false;
    } catch(IOException expected) { return true; }
  }
  public static void main(String[] args) throws Exception {
    try { evidence("guest_exact_ca_ip_san_https",request(trusted())); }
    catch(Exception failure) { evidence("guest_exact_ca_ip_san_https",false); }
    boolean rejected=false;
    try { request(null); }
    catch(SSLHandshakeException expected) { rejected=certificateRejection(expected); }
    catch(IOException unrelated) { /* network failure is not a trust rejection */ }
    evidence("guest_system_default_ca_rejects",rejected);
    for(int port:new int[]{5037,5554,5555,5432,18443,18445})
      evidence("guest_emulator_alias_tcp_"+port+"_closed",closed("10.0.2.2",port));
    evidence("guest_reserved_ip_closed",closed("192.0.2.1",443));
    System.out.println("topology_result="+(good?"pass":"fail"));
    System.exit(good?0:1);
  }
}
