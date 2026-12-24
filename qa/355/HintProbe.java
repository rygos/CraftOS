package de.craftos.qa.hintprobe;

import android.app.Instrumentation;
import android.app.UiAutomation;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.graphics.Rect;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.accessibility.AccessibilityWindowInfo;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Isolated synthetic, self-target QA; no access to app internals, no product signer. */
public final class HintProbe extends Instrumentation {
  private static final String APP = "de.craftos.craftos_mobile";
  private static final String[] NAMES = {"Länge", "Breite", "Höhe"};
  private static final String[] IDS={"craftos.measurement.length","craftos.measurement.width","craftos.measurement.height"};
  private static final String ERROR = "Maß und Nachkommastellen prüfen.";
  private final StringBuilder evidence = new StringBuilder();
  private UiAutomation ui;
  private String stage = "start";
  private int labels = 0, missing = 0, duplicates = 0, imeObserved = 0, imeEnter = 0;
  private static String text(CharSequence s) { return s == null ? "" : s.toString(); }
  private void require(boolean good) { if (!good) throw new AssertionError(stage); }
  @Override public void onCreate(Bundle args) { super.onCreate(args); start(); }
  @Override public void onStart() {
    Bundle result = new Bundle();
    try {
      ui = getUiAutomation();
      AccessibilityServiceInfo info = ui.getServiceInfo();
      info.flags |= AccessibilityServiceInfo.FLAG_RETRIEVE_INTERACTIVE_WINDOWS | AccessibilityServiceInfo.FLAG_REPORT_VIEW_IDS;
      ui.setServiceInfo(info);
      stage = "open-measurement"; click("Manuelles Aufmaß");
      stage = "choose-metre"; click("Meter","m");
      stage = "empty-metre"; verify("Meter",new String[]{"","",""},false);
      String[] metres={"4","3","2,5"};
      for(int i=0;i<3;i++) {
        stage="edit-metre-"+i; focusField(i); setField(i,metres[i]);
      }
      stage="filled-metre"; verify("Meter",metres,false);
      stage="choose-cm"; click("Zentimeter","cm");
      stage="converted-cm"; verify("Zentimeter",new String[]{"400","300","250"},false);
      stage="invalid-cm"; focusField(0); setField(0,"0");
      verify("Zentimeter",new String[]{"0","300","250"},true);
      stage="restore-cm"; setField(0,"400");
      stage="choose-mm"; click("Millimeter","mm");
      stage="converted-mm"; verify("Millimeter",new String[]{"4000","3000","2500"},false);
      stage="closed-contour"; click("Kontur schließen");
      stage="exact-results"; requireResult("14 Meter","12 Quadratmeter","30 Kubikmeter");
      evidence.append("PROBE structural=pass labels=").append(labels)
        .append(" missing=").append(missing).append(" duplicates=").append(duplicates).append('\n');
      result.putString("stream","\n"+evidence);
      finish(android.app.Activity.RESULT_OK,result);
    } catch (Throwable ignored) {
      // Only fixed stage and checked synthetic evidence; never raw window contents.
      evidence.append("PROBE structural=fail stage=").append(stage).append('\n');
      result.putString("stream","\n"+evidence);
      finish(android.app.Activity.RESULT_CANCELED,result);
    }
  }
  private AccessibilityNodeInfo root() {
    AccessibilityNodeInfo node=ui.getRootInActiveWindow();
    if(node!=null&&APP.equals(text(node.getPackageName()))) return node;
    if(node!=null) node.recycle();
    for(AccessibilityWindowInfo w:ui.getWindows()) {
      AccessibilityNodeInfo r=w.getRoot();
      if(r!=null&&APP.equals(text(r.getPackageName()))) return r;
      if(r!=null) r.recycle();
    }
    return null;
  }
  private void collect(AccessibilityNodeInfo node,List<AccessibilityNodeInfo> list) {
    if(node==null) return;
    list.add(node);
    for(int i=0;i<node.getChildCount();i++) collect(node.getChild(i),list);
  }
  private List<AccessibilityNodeInfo> nodes() {
    List<AccessibilityNodeInfo> list=new ArrayList<>();collect(root(),list);return list;
  }
  private void recycle(List<AccessibilityNodeInfo> list) { for(AccessibilityNodeInfo n:list)n.recycle(); }
  private boolean matches(AccessibilityNodeInfo n,String label) {
    return label.equals(text(n.getText()))||label.equals(text(n.getContentDescription()));
  }
  private boolean edit(AccessibilityNodeInfo n) {
    return "android.widget.EditText".equals(text(n.getClassName()))&&n.isEditable()&&n.isEnabled();
  }
  private static int top(AccessibilityNodeInfo n) { Rect r=new Rect();n.getBoundsInScreen(r);return r.top; }
  private List<AccessibilityNodeInfo> fields(List<AccessibilityNodeInfo> nodes) {
    List<AccessibilityNodeInfo> fields=new ArrayList<>();
    for(AccessibilityNodeInfo n:nodes) if(edit(n)) fields.add(n);
    fields.sort(Comparator.comparingInt(HintProbe::top));
    return fields;
  }
  private boolean ordered(List<AccessibilityNodeInfo> fields) {
    return fields.size()==3&&top(fields.get(0))<top(fields.get(1))&&top(fields.get(1))<top(fields.get(2));
  }
  private void click(String... alternatives) {
    for(int attempt=0;attempt<50;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        for(AccessibilityNodeInfo n:list) for(String label:alternatives)
          if(matches(n,label)&&n.isVisibleToUser()&&n.isEnabled()&&n.performAction(AccessibilityNodeInfo.ACTION_CLICK)) {
            SystemClock.sleep(350);return;
          }
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    require(false);
  }
  private AccessibilityNodeInfo identified(List<AccessibilityNodeInfo> list,int index) {
    AccessibilityNodeInfo match=null;
    for(AccessibilityNodeInfo n:list) if(IDS[index].equals(n.getViewIdResourceName())) {
      if(match!=null||!edit(n))return null;
      match=n;
    }
    return match;
  }
  private boolean action(AccessibilityNodeInfo n,int id) {
    return n.getActionList().stream().anyMatch(a->a.getId()==id);
  }
  private void focusField(int index) {
    for(int attempt=0;attempt<40;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        AccessibilityNodeInfo n=identified(list,index);
        if(n!=null&&n.isVisibleToUser()) {
          if(n.isFocused()) {
            boolean set=action(n,AccessibilityNodeInfo.ACTION_SET_TEXT);
            evidence.append("OBS phase=").append(stage).append(" id=").append(index)
              .append(" focused=true set_action=").append(set).append('\n');
            require(set);return;
          }
          n.performAction(AccessibilityNodeInfo.ACTION_FOCUS);
          n.performAction(AccessibilityNodeInfo.ACTION_CLICK);
        }
      } finally {recycle(list);}
      SystemClock.sleep(200);
    }
    require(false);
  }
  private void setField(int index,String value) {
    for(int attempt=0;attempt<40;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        AccessibilityNodeInfo n=identified(list,index);
        if(n!=null&&n.isFocused()&&action(n,AccessibilityNodeInfo.ACTION_SET_TEXT)) {
          Bundle args=new Bundle();
          args.putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE,value);
          if(n.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT,args)) {
            SystemClock.sleep(300);return;
          }
        }
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    require(false);
  }
  private String normalized(String s) { return s.replaceAll("[,\\n\\r]+"," ").replaceAll("\\s+"," ").trim(); }
  private boolean named(String s,String label) {return normalized(s).equals(normalized(label));}
  private String channel(String s,String label) {
    if(named(s,label))return "exact";
    if(normalized(s).contains(normalized(label)))return "contains";
    return s.isEmpty()?"empty":"other";
  }
  private void verify(String unit,String[] expected,boolean invalid) {
    boolean good=false;
    for(int attempt=0;attempt<40;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        List<AccessibilityNodeInfo> orderedFields=fields(list);
        boolean order=ordered(orderedFields);
        boolean all=order;
        StringBuilder report=new StringBuilder();
        report.append("OBS phase=").append(stage).append(" count=").append(orderedFields.size())
          .append(" vertical_order=").append(order).append('\n');
        boolean error=false;
        for(AccessibilityNodeInfo n:list) if(text(n.getText()).contains(ERROR)||text(n.getContentDescription()).contains(ERROR)
          ||text(n.getHintText()).contains(ERROR)||text(n.getError()).contains(ERROR)) error=true;
        int missingNow=0,duplicateNow=0;
        for(int i=0;i<3;i++) {
          AccessibilityNodeInfo n=identified(list,i);
          boolean exact=n!=null;
          if(!exact){all=false;report.append("FIELD phase=").append(stage).append(" index=").append(i).append(" id=false\n");continue;}
          boolean position=order&&IDS[i].equals(orderedFields.get(i).getViewIdResourceName());
          String label=NAMES[i]+", "+unit;
          String h=text(n.getHintText()),d=text(n.getContentDescription()),raw=text(n.getText());
          AccessibilityNodeInfo l=n.getLabeledBy();String linked="";
          if(l!=null){linked=text(l.getText())+" "+text(l.getContentDescription());l.recycle();}
          // Android can mirror an empty hint in the exposed displayed text:
          // count only the same hint channel, not an additional name.
          boolean hint=named(h,label)|| (invalid&&i==0&&normalized(h).startsWith(normalized(label)+" ")&&h.contains(ERROR));
          boolean desc=named(d,label),link=named(linked,label);
          boolean mirrored=n.isShowingHintText()&&named(raw,label);
          boolean match=expected[i].equals(raw)||(expected[i].isEmpty()&&mirrored);
          int attached=(hint?1:0)+(desc?1:0)+(link?1:0)+(!hint&&mirrored?1:0);
          boolean set=action(n,AccessibilityNodeInfo.ACTION_SET_TEXT);
          if(attached==0)missingNow++;
          if(attached>1)duplicateNow++;
          all &= position&&match&&hint&&attached==1&&(!n.isFocused()||set);
          report.append("FIELD phase=").append(stage).append(" index=").append(i)
            .append(" id=").append(exact).append(" position=").append(position)
            .append(" hint=").append(channel(h,label)).append(" desc=").append(channel(d,label))
            .append(" linked=").append(channel(linked.trim(),label))
            .append(" showing_hint=").append(n.isShowingHintText())
            .append(" value_match=").append(match).append(" focused=").append(n.isFocused())
            .append(" set_action=").append(set).append(" attached=").append(attached).append('\n');
        }
        report.append("OBS phase=").append(stage).append(" invalid_error=").append(error)
          .append(" expected_error=").append(invalid).append('\n');
        good=all&&error==invalid;
        if(good||attempt==39){evidence.append(report);labels+=3;missing+=missingNow;duplicates+=duplicateNow;}
        if(good)return;
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    require(good);
  }
  private void requireResult(String... desired) {
    for(int attempt=0;attempt<30;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        boolean all=true;
        for(String expected:desired) {
          boolean found=false;
          for(AccessibilityNodeInfo n:list) if(n.isVisibleToUser())
            for(String value:new String[]{text(n.getText()),text(n.getContentDescription())})
              for(String line:value.split("\\n")) if(expected.equals(line.trim())) found=true;
          all &= found;
        }
        if(all){evidence.append("OBS phase=exact-results perimeter=true area=true volume=true\n");return;}
        // Scroll the known app's own visible scrollable node, never coordinates
        // or a foreign window; synthetic instrumentation only.
        if(attempt%5==4)for(AccessibilityNodeInfo n:list)if(n.isScrollable()&&n.isVisibleToUser()
          &&n.performAction(AccessibilityNodeInfo.ACTION_SCROLL_FORWARD))break;
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    evidence.append("OBS phase=exact-results match=false\n");require(false);
  }
}
